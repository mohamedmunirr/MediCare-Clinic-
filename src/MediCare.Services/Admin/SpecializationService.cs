using MediCare.Data.Entities;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Services.Admin;

// Owner: Ashraf (admin side). Real ISpecializationService, chosen with Features:UseFakeSpecialization = false.
public class SpecializationService : ISpecializationService
{
    private readonly IUnitOfWork _uow;
    public SpecializationService(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<SpecializationDto>> ListAsync(CancellationToken ct = default) =>
        await _uow.Repository<Specialization>().Query()
            .OrderBy(s => s.Name)
            .Select(s => new SpecializationDto(s.Id, s.Name, s.DoctorSpecializations.Count))
            .ToListAsync(ct);

    public async Task<ServiceResult<int>> AddAsync(string name, CancellationToken ct = default)
    {
        if (AdminRules.ValidateSpecializationName(name) is { } bad) return ServiceResult<int>.Fail(bad.ErrorCode!, bad.Message);
        var clean = name.Trim();
        var repo = _uow.Repository<Specialization>();
        // Case-insensitive on purpose ("cardiology" = "Cardiology"). Written with ToLower so it does not depend on the
        // database collation: SQL Server's default is case-insensitive, SQLite (tests) is not.
        var lower = clean.ToLowerInvariant();
        if (await repo.Query().AnyAsync(s => s.Name.ToLower() == lower, ct))
            return ServiceResult<int>.Fail(ErrorCodes.Invalid, $"{clean} already exists.");

        var entity = new Specialization { Name = clean };
        await repo.AddAsync(entity, ct);
        try
        {
            await _uow.CompleteAsync(ct);
        }
        catch (DbUpdateException)   // another admin added the same name a moment ago
        {
            return ServiceResult<int>.Fail(ErrorCodes.Invalid, $"{clean} already exists.");
        }
        return ServiceResult<int>.Ok(entity.Id);
    }

    public async Task<ServiceResult> RemoveAsync(int id, CancellationToken ct = default)
    {
        var repo = _uow.Repository<Specialization>();
        var entity = await repo.Query(tracking: true).Include(s => s.DoctorSpecializations).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entity is null) return ServiceResult.Fail(ErrorCodes.NotFound);
        if (entity.DoctorSpecializations.Count > 0) return ServiceResult.Fail(ErrorCodes.InvalidState, "Specialization is in use.");
        repo.Remove(entity);
        await _uow.CompleteAsync(ct);
        return ServiceResult.Ok();
    }
}
