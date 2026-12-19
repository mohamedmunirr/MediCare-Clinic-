using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Accounts;

/// <summary>ASP.NET Core Identity implementation of Malak's account contract.</summary>
public sealed class IdentityAccountService : IAccountService
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly ApplicationDbContext _db;
    private readonly IDoctorProfileService _doctors;
    private readonly IClinicSettingsService? _settings;
    private readonly ILogger<IdentityAccountService> _log;

    public IdentityAccountService(
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        ApplicationDbContext db,
        IDoctorProfileService doctors,
        ILogger<IdentityAccountService> log,
        IClinicSettingsService? settings = null)
    {
        _users = users;
        _signIn = signIn;
        _db = db;
        _doctors = doctors;
        _log = log;
        _settings = settings;
    }

    public async Task<ServiceResult<string>> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken ct = default)
    {
        var validation = ValidateRegistration(request.FullName, request.Email, request.Phone, request.Password);
        if (validation is not null) return ServiceResult<string>.Fail(ErrorCodes.Invalid, validation);
        if (!PhoneNumberNormalizer.TryNormalize(request.Phone, out var phone))
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "Phone number must use international format, for example +201001234567.");

        var profileError = ProfileValidation.Validate(request.DateOfBirth, request.Gender, request.BloodType, request.Allergies, null);
        if (profileError is not null) return ServiceResult<string>.Fail(ErrorCodes.Invalid, profileError);

        var email = request.Email.Trim();
        if (await _users.FindByEmailAsync(email) is not null)
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "This email is already registered.");

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var user = NewUser(request.FullName, email, phone);
            var created = await _users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return ServiceResult<string>.Fail(ErrorCodes.Invalid, Describe(created));
            }

            var roleResult = await _users.AddToRoleAsync(user, Roles.Patient);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return ServiceResult<string>.Fail(ErrorCodes.Invalid, Describe(roleResult));
            }

            _db.PatientProfiles.Add(new PatientProfile
            {
                UserId = user.Id,
                DateOfBirth = request.DateOfBirth,
                Gender = ProfileValidation.CanonicalGender(request.Gender),
                BloodType = ProfileValidation.CanonicalBloodType(request.BloodType),
                Allergies = string.IsNullOrWhiteSpace(request.Allergies) ? null : request.Allergies.Trim(),
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            _db.NotificationPreferences.Add(DefaultPreferences(user.Id));
            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ServiceResult<string>.Ok(user.Id);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(ct);
            _log.LogWarning(ex, "Patient registration failed while saving the profile.");
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "The patient profile could not be saved. Check whether the email is already registered.");
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct);
            _log.LogError(ex, "Patient registration failed.");
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "Registration could not be completed.");
        }
    }

    public async Task<ServiceResult<string>> RegisterDoctorAsync(RegisterDoctorRequest request, CancellationToken ct = default)
    {
        var validation = ValidateRegistration(request.FullName, request.Email, request.Phone, request.Password);
        if (validation is not null) return ServiceResult<string>.Fail(ErrorCodes.Invalid, validation);
        if (request.SpecializationId <= 0 || string.IsNullOrWhiteSpace(request.City) || request.Fee <= 0 || string.IsNullOrWhiteSpace(request.LicenseNumber))
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "Specialization, city, a positive consultation fee, and medical license number are required.");
        if (request.City.Trim().Length > 100 || request.LicenseNumber.Trim().Length > 50 || request.Fee > 100_000m)
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "City (max 100 characters), license number (max 50 characters) or consultation fee is out of range.");
        if (!PhoneNumberNormalizer.TryNormalize(request.Phone, out var phone))
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "Phone number must use international format, for example +201001234567.");

        var email = request.Email.Trim();
        if (await _users.FindByEmailAsync(email) is not null)
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "This email is already registered.");
        if (!await _db.Specializations.AnyAsync(x => x.Id == request.SpecializationId, ct))
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "The selected specialization does not exist.");
        if (await _db.DoctorProfiles.AnyAsync(x => x.LicenseNumber == request.LicenseNumber.Trim(), ct))
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "This medical license number is already registered.");

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var user = NewUser(request.FullName, email, phone);
            var created = await _users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return ServiceResult<string>.Fail(ErrorCodes.Invalid, Describe(created));
            }

            var roleResult = await _users.AddToRoleAsync(user, Roles.Doctor);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return ServiceResult<string>.Fail(ErrorCodes.Invalid, Describe(roleResult));
            }

            // Leqaa owns the DoctorProfile implementation. Until her EF service is switched on,
            // the registered profile is held by FakeDoctorProfileService for this development session.
            var doctorResult = await _doctors.CreatePendingAsync(new CreateDoctorProfileRequest(
                user.Id, request.FullName.Trim(), request.SpecializationId, request.City.Trim(), request.Fee,
                null, null, request.LicenseNumber.Trim()), ct);
            if (!doctorResult.Success)
            {
                await transaction.RollbackAsync(ct);
                return ServiceResult<string>.Fail(doctorResult.ErrorCode ?? ErrorCodes.Invalid,
                    doctorResult.Message ?? "The doctor profile could not be created.");
            }

            // Admin Settings: ApproveDoctorsManually = false approves new doctor registrations immediately.
            var approveManually = true;
            if (_settings is not null)
            {
                try { approveManually = (await _settings.GetAsync(ct)).ApproveDoctorsManually; }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning(ex, "Clinic settings could not be read; the new doctor stays pending approval.");
                }
            }
            if (!approveManually)
            {
                var approved = await _doctors.SetStatusAsync(doctorResult.Data, DoctorStatus.Approved, ct);
                if (!approved.Success)
                {
                    await transaction.RollbackAsync(ct);
                    return ServiceResult<string>.Fail(approved.ErrorCode ?? ErrorCodes.Invalid,
                        approved.Message ?? "The doctor profile could not be approved automatically.");
                }
            }

            _db.NotificationPreferences.Add(DefaultPreferences(user.Id));
            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ServiceResult<string>.Ok(user.Id);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(ct);
            _log.LogWarning(ex, "Doctor registration failed while saving the account.");
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "The doctor account could not be saved.");
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct);
            _log.LogError(ex, "Doctor registration failed.");
            return ServiceResult<string>.Fail(ErrorCodes.Invalid, "Registration could not be completed.");
        }
    }

    public async Task<ServiceResult<SignInResultDto>> SignInAsync(SignInRequest request, CancellationToken ct = default)
    {
        var user = await _users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return ServiceResult<SignInResultDto>.Fail(ErrorCodes.Invalid, "Email or password is incorrect.");

        var passwordCheck = await _signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!passwordCheck.Succeeded)
        {
            var message = passwordCheck.IsLockedOut
                ? "This account is temporarily locked. Please try again later."
                : "Email or password is incorrect.";
            return ServiceResult<SignInResultDto>.Fail(ErrorCodes.Invalid, message);
        }

        var roles = await _users.GetRolesAsync(user);
        var role = roles.Contains(Roles.Admin) ? Roles.Admin
            : roles.Contains(Roles.Doctor) ? Roles.Doctor
            : roles.Contains(Roles.Patient) ? Roles.Patient
            : null;
        if (role is null)
            return ServiceResult<SignInResultDto>.Fail(ErrorCodes.NotAllowed, "This account does not have an application role.");

        if (role == Roles.Patient)
        {
            var patient = await _db.PatientProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user.Id, ct);
            if (patient is null || !patient.IsActive)
                return ServiceResult<SignInResultDto>.Fail(ErrorCodes.NotAllowed, "This patient account is inactive or has no patient profile.");
        }
        else if (role == Roles.Doctor)
        {
            var profile = await _doctors.GetByUserIdAsync(user.Id, ct);
            if (!profile.Success || profile.Data is null)
                return ServiceResult<SignInResultDto>.Fail(ErrorCodes.NotAllowed, "The doctor profile is not available yet.");
            if (profile.Data.Status != DoctorStatus.Approved)
            {
                var message = profile.Data.Status switch
                {
                    DoctorStatus.Rejected => "Your doctor registration was rejected. Please contact the Admin.",
                    DoctorStatus.Suspended => "This doctor account is suspended. Please contact the Admin.",
                    _ => "Your doctor account is pending admin approval. Please try again after approval."
                };
                return ServiceResult<SignInResultDto>.Fail(ErrorCodes.NotAllowed, message);
            }
        }

        await _signIn.SignInAsync(user, isPersistent: request.RememberMe);
        var path = role switch
        {
            Roles.Patient => "/",
            Roles.Doctor => "/Dashboard/Doctor",
            Roles.Admin => "/Admin/Overview",
            _ => "/"
        };
        return ServiceResult<SignInResultDto>.Ok(new SignInResultDto(user.Id, role, path));
    }

    public Task SignOutAsync(CancellationToken ct = default) => _signIn.SignOutAsync();

    private static ApplicationUser NewUser(string fullName, string email, string phone) => new()
    {
        UserName = email,
        Email = email,
        PhoneNumber = phone,
        FullName = fullName.Trim(),
        CreatedAtUtc = DateTime.UtcNow,
        EmailConfirmed = true
    };

    private static NotificationPreference DefaultPreferences(string userId) => new()
    {
        UserId = userId,
        SmsEnabled = true,
        EmailEnabled = true,
        ReminderEnabled = true,
        InAppEnabled = true
    };

    private static string? ValidateRegistration(string fullName, string email, string phone, string password)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length < 2 || fullName.Trim().Length > 100)
            return "Enter your full name (2 to 100 characters).";
        if (string.IsNullOrWhiteSpace(email) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            return "Enter a valid email address.";
        if (string.IsNullOrWhiteSpace(phone)) return "Phone number is required.";
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8) return "Password must contain at least 8 characters.";
        if (password.Length > 128) return "Password must be 128 characters or fewer.";
        return null;
    }

    private static string Describe(IdentityResult result) => string.Join("; ", result.Errors.Select(e => e.Description));
}

public static class PhoneNumberNormalizer
{
    /// <summary>Normalizes a phone number to E.164; spaces, dashes and parentheses are allowed in the input.</summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var trimmed = input.Trim();
        // Accept only E.164 punctuation/spacing; do not silently discard letters or other characters.
        if (!System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^\+[0-9\s().-]+$")) return false;
        var compact = new string(trimmed.Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (!System.Text.RegularExpressions.Regex.IsMatch(compact, @"^\+[1-9]\d{7,14}$")) return false;
        normalized = compact;
        return true;
    }
}
