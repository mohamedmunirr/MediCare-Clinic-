using Microsoft.EntityFrameworkCore;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Implementations.Doctors;

public class DoctorProfileService : IDoctorProfileService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClinicSettingsService? _settings;
    private readonly ILogger<DoctorProfileService>? _log;

    public DoctorProfileService(IUnitOfWork unitOfWork, IClinicSettingsService? settings = null, ILogger<DoctorProfileService>? log = null)
    {
        _unitOfWork = unitOfWork;
        _settings = settings;
        _log = log;
    }

    public async Task<ServiceResult<int>> CreatePendingAsync(
        CreateDoctorProfileRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.UserId) ||
            string.IsNullOrWhiteSpace(request.City) ||
            request.Fee < 0)
        {
            return ServiceResult<int>.Fail(ErrorCodes.Invalid);
        }

        var existing = await _unitOfWork.Doctors.Query()
            .AnyAsync(x => x.UserId == request.UserId, ct);

        if (existing)
            return ServiceResult<int>.Fail(ErrorCodes.InvalidState);

        var specialization = await _unitOfWork.Repository<Specialization>()
            .GetByIdAsync(request.SpecializationId, ct);

        if (specialization is null)
            return ServiceResult<int>.Fail(ErrorCodes.NotFound);

        var slotMinutes = 30;
        if (_settings is not null)
        {
            try { slotMinutes = (await _settings.GetAsync(ct)).DefaultSlotMinutes; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log?.LogWarning(ex, "Clinic settings could not be read; using the 30 minute default slot.");
            }
        }

        var doctor = new DoctorProfile
        {
            UserId = request.UserId,
            City = request.City,
            Hospital = request.Hospital,
            Bio = request.Bio,
            ConsultationFee = request.Fee,
            SlotMinutes = slotMinutes,
            LicenseNumber = request.LicenseNumber,
            Status = DoctorStatus.Pending
        };

        await _unitOfWork.Doctors.AddAsync(doctor, ct);
        await _unitOfWork.CompleteAsync(ct);

        var doctorSpecialization = new DoctorSpecialization
        {
            DoctorId = doctor.Id,
            SpecializationId = request.SpecializationId,
            IsPrimary = true
        };

        await _unitOfWork.Repository<DoctorSpecialization>()
            .AddAsync(doctorSpecialization, ct);

        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult<int>.Ok(doctor.Id);
    }

    public async Task<ServiceResult> SetStatusAsync(
        int doctorId,
        DoctorStatus status,
        CancellationToken ct = default)
    {
        var doctor = await _unitOfWork.Doctors.GetByIdAsync(doctorId, ct);

        if (doctor is null)
            return ServiceResult.Fail(ErrorCodes.NotFound);

        doctor.Status = status;

        _unitOfWork.Doctors.Update(doctor);
        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult.Ok();
    }

    public async Task<bool> IsApprovedAsync(
        string userId,
        CancellationToken ct = default)
    {
        return await _unitOfWork.Doctors.Query()
            .AnyAsync(
                x => x.UserId == userId &&
                     x.Status == DoctorStatus.Approved,
                ct);
    }

    public async Task<ServiceResult<DoctorProfileDto>> GetAsync(
        int doctorId,
        CancellationToken ct = default)
    {
        var doctor = await _unitOfWork.Doctors.GetWithDetailsAsync(doctorId, ct);

        if (doctor is null)
            return ServiceResult<DoctorProfileDto>.Fail(ErrorCodes.NotFound);

        return ServiceResult<DoctorProfileDto>.Ok(MapToDto(doctor));
    }

    public async Task<ServiceResult<AdminDoctorDetailDto>> GetForAdminAsync(
        int doctorId,
        CancellationToken ct = default)
    {
        var doctor = await _unitOfWork.Doctors.GetWithDetailsAsync(doctorId, ct);
        if (doctor is null)
            return ServiceResult<AdminDoctorDetailDto>.Fail(ErrorCodes.NotFound);

        return ServiceResult<AdminDoctorDetailDto>.Ok(new AdminDoctorDetailDto(
            MapToDto(doctor),
            doctor.User?.Email,
            doctor.User?.PhoneNumber,
            doctor.LicenseNumber));
    }

    public async Task<ServiceResult<DoctorProfileDto>> GetByUserIdAsync(
        string userId,
        CancellationToken ct = default)
    {
        var doctor = await _unitOfWork.Doctors.Query()
            .Include(x => x.User)
            .Include(x => x.DoctorSpecializations)
                .ThenInclude(x => x.Specialization)
            .FirstOrDefaultAsync(x => x.UserId == userId, ct);

        if (doctor is null)
            return ServiceResult<DoctorProfileDto>.Fail(ErrorCodes.NotFound);

        return ServiceResult<DoctorProfileDto>.Ok(MapToDto(doctor));
    }

    public async Task<ServiceResult> UpdateAsync(
     int doctorId,
     UpdateDoctorProfileRequest request,
     CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.City) || request.Fee < 0)
            return ServiceResult.Fail(ErrorCodes.Invalid);

        var doctor = await _unitOfWork.Doctors.Query(tracking: true)
            .FirstOrDefaultAsync(x => x.Id == doctorId, ct);

        if (doctor is null)
            return ServiceResult.Fail(ErrorCodes.NotFound);

        doctor.City = request.City;
        doctor.Hospital = request.Hospital;
        doctor.Bio = request.Bio;
        doctor.ConsultationFee = request.Fee;
        doctor.YearsExperience = request.YearsExperience;

        if (!string.IsNullOrWhiteSpace(request.ProfileImagePath))
            doctor.ProfileImagePath = request.ProfileImagePath;

        await _unitOfWork.CompleteAsync(ct);
        return ServiceResult.Ok();
    }

    public async Task<IReadOnlyList<DoctorProfileDto>> ListForAdminAsync(
        DoctorStatus? status = null,
        string? search = null,
        CancellationToken ct = default)
    {
        IQueryable<DoctorProfile> query = _unitOfWork.Doctors.Query()
            .Include(x => x.User)
            .Include(x => x.DoctorSpecializations)
                .ThenInclude(x => x.Specialization);

        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(x =>
                x.User.FullName.Contains(search) ||
                x.City.Contains(search));
        }

        var doctors = await query.ToListAsync(ct);

        return doctors.Select(MapToDto).ToList();
    }

    private static DoctorProfileDto MapToDto(DoctorProfile doctor)
    {
        var primarySpecialization = doctor.DoctorSpecializations
            .FirstOrDefault(x => x.IsPrimary)
            ?? doctor.DoctorSpecializations.FirstOrDefault();

        return new DoctorProfileDto(
            doctor.Id,
            doctor.UserId,
            doctor.User?.FullName ?? "",
            primarySpecialization?.SpecializationId ?? 0,
            primarySpecialization?.Specialization?.Name ?? "General",
            doctor.City,
            doctor.Hospital,
            doctor.Bio,
            doctor.ConsultationFee,
            doctor.SlotMinutes,
            doctor.Status,
            doctor.YearsExperience,
            doctor.ProfileImagePath
        );
    }
}