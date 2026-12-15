using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Services.Accounts;

/// <summary>Database-backed patient profile implementation. Medical records remain read-only in the patient portal.</summary>
public sealed class EfPatientService : IPatientService
{
    private readonly ApplicationDbContext _db;
    public EfPatientService(ApplicationDbContext db) => _db = db;

    public async Task<ServiceResult<PatientProfileDto>> GetProfileAsync(int patientId, CancellationToken ct = default)
    {
        var profile = await _db.PatientProfiles.AsNoTracking().Include(x => x.User)
            .SingleOrDefaultAsync(x => x.Id == patientId, ct);
        return profile is null
            ? ServiceResult<PatientProfileDto>.Fail(ErrorCodes.NotFound, "Patient profile was not found.")
            : ServiceResult<PatientProfileDto>.Ok(Map(profile));
    }

    public async Task<ServiceResult<PatientProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return ServiceResult<PatientProfileDto>.Fail(ErrorCodes.Invalid, "User id is required.");
        var profile = await _db.PatientProfiles.AsNoTracking().Include(x => x.User)
            .SingleOrDefaultAsync(x => x.UserId == userId, ct);
        return profile is null
            ? ServiceResult<PatientProfileDto>.Fail(ErrorCodes.NotFound, "Patient profile was not found.")
            : ServiceResult<PatientProfileDto>.Ok(Map(profile));
    }

    public async Task<ServiceResult> UpdateProfileAsync(int patientId, UpdatePatientProfileRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length < 2)
            return ServiceResult.Fail(ErrorCodes.Invalid, "Full name must contain at least two characters.");

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(request.Phone))
        {
            if (!PhoneNumberNormalizer.TryNormalize(request.Phone, out phone))
                return ServiceResult.Fail(ErrorCodes.Invalid, "Phone number must use international format, for example +201001234567.");
        }

        if (request.FullName.Trim().Length > 100)
            return ServiceResult.Fail(ErrorCodes.Invalid, "Full name must be 100 characters or fewer.");
        var profileError = ProfileValidation.Validate(request.DateOfBirth, request.Gender, request.BloodType, request.Allergies, request.MedicalHistory);
        if (profileError is not null) return ServiceResult.Fail(ErrorCodes.Invalid, profileError);

        var profile = await _db.PatientProfiles.Include(x => x.User)
            .SingleOrDefaultAsync(x => x.Id == patientId, ct);
        if (profile is null) return ServiceResult.Fail(ErrorCodes.NotFound, "Patient profile was not found.");

        profile.User.FullName = request.FullName.Trim();
        profile.User.PhoneNumber = phone;
        profile.DateOfBirth = request.DateOfBirth;
        profile.Gender = ProfileValidation.CanonicalGender(request.Gender);
        profile.BloodType = ProfileValidation.CanonicalBloodType(request.BloodType);
        profile.Allergies = Clean(request.Allergies);
        profile.MedicalHistory = Clean(request.MedicalHistory);

        await _db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SetAccessAsync(int patientId, bool active, CancellationToken ct = default)
    {
        var profile = await _db.PatientProfiles.Include(x => x.User).SingleOrDefaultAsync(x => x.Id == patientId, ct);
        if (profile is null) return ServiceResult.Fail(ErrorCodes.NotFound, "Patient profile was not found.");
        var wasActive = profile.IsActive;
        profile.IsActive = active;
        // Deactivating a patient rotates the security stamp so an already signed-in session is rejected
        // the next time Identity validates the cookie (see SecurityStampValidatorOptions in Program.cs).
        if (wasActive && !active && profile.User is not null)
            profile.User.SecurityStamp = Guid.NewGuid().ToString();
        await _db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    public async Task<PagedResult<PatientProfileDto>> SearchAsync(string? query, bool? active, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var source = _db.PatientProfiles.AsNoTracking().Include(x => x.User).AsQueryable();
        if (active is not null) source = source.Where(x => x.IsActive == active.Value);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            var digits = new string(term.Where(char.IsDigit).ToArray());
            var hasPatientId = int.TryParse(digits, out var patientId);
            source = source.Where(x => x.User.FullName.Contains(term)
                || (x.User.Email != null && x.User.Email.Contains(term))
                || x.UserId.Contains(term)
                || (digits.Length >= 3 && x.User.PhoneNumber != null && x.User.PhoneNumber.Contains(digits))
                || (hasPatientId && x.Id == patientId));
        }

        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new PatientProfileDto(x.Id, x.UserId, x.User.FullName, x.User.Email!, x.User.PhoneNumber,
                x.DateOfBirth, x.BloodType, x.Allergies, x.MedicalHistory, x.IsActive) { Gender = x.Gender })
            .ToListAsync(ct);
        return new PagedResult<PatientProfileDto>(items, total, page, pageSize);
    }

    private static PatientProfileDto Map(PatientProfile profile) => new(
        profile.Id, profile.UserId, profile.User.FullName, profile.User.Email ?? string.Empty,
        profile.User.PhoneNumber, profile.DateOfBirth, profile.BloodType, profile.Allergies,
        profile.MedicalHistory, profile.IsActive) { Gender = profile.Gender };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
