using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Fakes;

// Owner: Malak. Replace with the real Identity-based implementations.
public class FakeAccountService : FakeBase, IAccountService
{
    private readonly FakeStore _s;
    private readonly IDoctorProfileService _doctors;
    private readonly IClinicSettingsService? _settings;

    public FakeAccountService(FakeStore s, IDoctorProfileService doctors, IClinicSettingsService? settings = null)
    {
        _s = s;
        _doctors = doctors;
        _settings = settings;
    }

    public Task<ServiceResult<string>> RegisterPatientAsync(RegisterPatientRequest r, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            if (_s.Accounts.Any(a => a.Email.Equals(r.Email, StringComparison.OrdinalIgnoreCase))
                || _s.Patients.Any(p => p.Email.Equals(r.Email, StringComparison.OrdinalIgnoreCase)))
                return Fail<string>(ErrorCodes.Invalid, "This email is already registered.");

            var id = _s.NextId++;
            var userId = "pat-user-" + id;
            _s.Patients.Add(new PatientProfileDto(id, userId, r.FullName, r.Email, r.Phone, r.DateOfBirth,
                r.BloodType, r.Allergies, null, true) { Gender = r.Gender });
            _s.Accounts.Add(new FakeAccountRecord(userId, r.FullName, r.Email, r.Phone, Roles.Patient,
                FakePasswordHasher.Hash(r.Password), PatientId: id));
            _s.Preferences[userId] = new NotificationPreferenceDto(true, true, true, true);
            return Ok(userId);
        }
    }

    public async Task<ServiceResult<string>> RegisterDoctorAsync(RegisterDoctorRequest r, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            if (_s.Accounts.Any(a => a.Email.Equals(r.Email, StringComparison.OrdinalIgnoreCase))
                || _s.Patients.Any(p => p.Email.Equals(r.Email, StringComparison.OrdinalIgnoreCase)))
                return ServiceResult<string>.Fail(ErrorCodes.Invalid, "This email is already registered.");
        }

        var userId = "doc-user-" + Guid.NewGuid().ToString("N")[..10];
        var created = await _doctors.CreatePendingAsync(
            new CreateDoctorProfileRequest(userId, r.FullName, r.SpecializationId, r.City, r.Fee,
                null, null, r.LicenseNumber), ct);

        if (!created.Success)
            return ServiceResult<string>.Fail(created.ErrorCode ?? ErrorCodes.Invalid,
                created.Message ?? "Could not create the doctor profile.");

        // Admin Settings: ApproveDoctorsManually = false approves new doctor registrations immediately.
        var approveManually = _s.Settings.ApproveDoctorsManually;
        if (_settings is not null)
        {
            try { approveManually = (await _settings.GetAsync(ct)).ApproveDoctorsManually; }
            catch (Exception ex) when (ex is not OperationCanceledException) { /* keep the store setting */ }
        }
        if (!approveManually)
        {
            var approved = await _doctors.SetStatusAsync(created.Data, DoctorStatus.Approved, ct);
            if (!approved.Success)
                return ServiceResult<string>.Fail(approved.ErrorCode ?? ErrorCodes.Invalid,
                    approved.Message ?? "Could not approve the doctor profile.");
        }

        lock (_s.Lock)
        {
            _s.Accounts.Add(new FakeAccountRecord(userId, r.FullName, r.Email, r.Phone, Roles.Doctor,
                FakePasswordHasher.Hash(r.Password), DoctorId: created.Data, LicenseNumber: r.LicenseNumber));
        }

        return ServiceResult<string>.Ok(userId);
    }

    public async Task<ServiceResult<SignInResultDto>> SignInAsync(SignInRequest r, CancellationToken ct = default)
    {
        FakeAccountRecord? account;
        lock (_s.Lock)
            account = _s.Accounts.FirstOrDefault(a => a.Email.Equals(r.Email, StringComparison.OrdinalIgnoreCase));

        if (account is null || !FakePasswordHasher.Verify(r.Password, account.PasswordHash))
            return ServiceResult<SignInResultDto>.Fail(ErrorCodes.Invalid, "Email or password is incorrect.");

        if (account.Role == Roles.Doctor && !await _doctors.IsApprovedAsync(account.UserId, ct))
        {
            var doctor = await _doctors.GetByUserIdAsync(account.UserId, ct);
            var message = doctor.Data?.Status switch
            {
                DoctorStatus.Rejected => "Your doctor registration was rejected. Please contact the Admin.",
                DoctorStatus.Suspended => "This doctor account is suspended. Please contact the Admin.",
                _ => "Your doctor account is pending admin approval. Please try again after approval."
            };
            return ServiceResult<SignInResultDto>.Fail(ErrorCodes.NotAllowed, message);
        }

        if (account.Role == Roles.Patient && account.PatientId is int patientId)
        {
            var patient = _s.Patients.FirstOrDefault(p => p.Id == patientId);
            if (patient is null || !patient.IsActive)
                return ServiceResult<SignInResultDto>.Fail(ErrorCodes.NotAllowed, "This patient account is inactive.");
        }

        var path = account.Role switch
        {
            Roles.Patient => "/",
            Roles.Doctor => "/Dashboard/Doctor",
            Roles.Admin => "/Admin/Overview",
            _ => "/"
        };

        return ServiceResult<SignInResultDto>.Ok(new SignInResultDto(account.UserId, account.Role, path));
    }

    public Task SignOutAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public class FakePatientService : FakeBase, IPatientService
{
    private readonly FakeStore _s;
    public FakePatientService(FakeStore s) => _s = s;

    public Task<ServiceResult<PatientProfileDto>> GetProfileAsync(int patientId, CancellationToken ct = default)
    {
        var p = _s.Patients.FirstOrDefault(x => x.Id == patientId);
        return p is null ? Fail<PatientProfileDto>(ErrorCodes.NotFound) : Ok(p);
    }

    public Task<ServiceResult<PatientProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default)
    {
        var p = _s.Patients.FirstOrDefault(x => x.UserId == userId) ?? (userId == "dev-patient" ? _s.Patients[0] : null);
        return p is null ? Fail<PatientProfileDto>(ErrorCodes.NotFound) : Ok(p);
    }

    public Task<ServiceResult> UpdateProfileAsync(int patientId, UpdatePatientProfileRequest r, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var i = _s.Patients.FindIndex(p => p.Id == patientId);
            if (i < 0) return Fail(ErrorCodes.NotFound);
            _s.Patients[i] = _s.Patients[i] with { FullName = r.FullName, Phone = r.Phone, DateOfBirth = r.DateOfBirth, Gender = r.Gender, BloodType = r.BloodType, Allergies = r.Allergies, MedicalHistory = r.MedicalHistory };
            return Ok();
        }
    }

    public Task<ServiceResult> SetAccessAsync(int patientId, bool active, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var i = _s.Patients.FindIndex(p => p.Id == patientId);
            if (i < 0) return Fail(ErrorCodes.NotFound);
            _s.Patients[i] = _s.Patients[i] with { IsActive = active };
            return Ok();
        }
    }

    public Task<PagedResult<PatientProfileDto>> SearchAsync(string? query, bool? active, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        // Name, patient id (12 or MC-000012) or phone digits, like the admin Patients screen in the prototype.
        var digits = new string((query ?? "").Where(char.IsDigit).ToArray());
        var q = _s.Patients.Where(p => (active is null || p.IsActive == active)
            && (string.IsNullOrWhiteSpace(query)
                || p.FullName.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)
                || (digits.Length > 0 && int.TryParse(digits, out var id) && id == p.Id)
                || (digits.Length >= 3 && new string((p.Phone ?? "").Where(char.IsDigit).ToArray()).Contains(digits))))
            .OrderBy(p => p.Id);
        return Task.FromResult(Page(q, page, pageSize));
    }
}

public class FakeNotificationService : INotificationService
{
    private readonly FakeStore _s;
    private readonly ILogger<FakeNotificationService> _log;
    public FakeNotificationService(FakeStore s, ILogger<FakeNotificationService> log) { _s = s; _log = log; }

    public Task PublishAsync(NotificationRequest r, CancellationToken ct = default)
    {
        try
        {
            // Reminders respect the Reminder preference, same as the real service.
            if (r.Type == NotificationType.AppointmentReminder
                && _s.Preferences.TryGetValue(r.UserId, out var prefs) && !prefs.Reminder)
                return Task.CompletedTask;
            lock (_s.Lock) _s.Notifications.Add((r.UserId, new NotificationDto(_s.NextId++, r.Type, r.Title, r.Body, r.Link, false, DateTime.UtcNow)));
            _log.LogInformation("Notification for {User}: {Title}", r.UserId, r.Title);
        }
        catch (Exception ex) { _log.LogError(ex, "Notification failed"); }   // never throw to the caller
        return Task.CompletedTask;
    }

    public Task<PagedResult<NotificationDto>> GetInboxAsync(string userId, NotificationFilter f, CancellationToken ct = default)
    {
        var q = _s.Notifications.Where(n => n.UserId == userId).Select(n => n.Item)
            .Where(n => (f.Type is null || n.Type == f.Type) && (f.UnreadOnly != true || !n.IsRead)).OrderByDescending(n => n.CreatedAtUtc).ToList();
        return Task.FromResult(new PagedResult<NotificationDto>(q.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).ToList(), q.Count, f.Page, f.PageSize));
    }

    public Task MarkReadAsync(string userId, int notificationId, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var i = _s.Notifications.FindIndex(n => n.UserId == userId && n.Item.Id == notificationId);
            if (i >= 0) _s.Notifications[i] = (userId, _s.Notifications[i].Item with { IsRead = true });
        }
        return Task.CompletedTask;
    }

    public Task MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        lock (_s.Lock)
            for (var i = 0; i < _s.Notifications.Count; i++)
                if (_s.Notifications[i].UserId == userId) _s.Notifications[i] = (userId, _s.Notifications[i].Item with { IsRead = true });
        return Task.CompletedTask;
    }

    public Task<int> UnreadCountAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(_s.Notifications.Count(n => n.UserId == userId && !n.Item.IsRead));

    public Task<NotificationPreferenceDto> GetPreferencesAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(_s.Preferences.TryGetValue(userId, out var p) ? p : new NotificationPreferenceDto(true, true, true, true));

    public Task SetPreferencesAsync(string userId, NotificationPreferenceDto preferences, CancellationToken ct = default)
    {
        _s.Preferences[userId] = preferences;
        return Task.CompletedTask;
    }
}

// Logs instead of sending. Used until the SignalR hub, Twilio and SendGrid are ready.
public class LogRealtimeNotifier : IRealtimeNotifier
{
    private readonly ILogger<LogRealtimeNotifier> _log;
    public LogRealtimeNotifier(ILogger<LogRealtimeNotifier> log) => _log = log;
    public Task PushAsync(string userId, string title, string body, CancellationToken ct = default) { _log.LogInformation("[realtime] {User}: {Title}", userId, title); return Task.CompletedTask; }
}

public class LogSmsSender : ISmsSender
{
    private readonly ILogger<LogSmsSender> _log;
    public LogSmsSender(ILogger<LogSmsSender> log) => _log = log;
    public Task SendAsync(string userId, string message, CancellationToken ct = default) { _log.LogInformation("[sms] {User}: {Message}", userId, message); return Task.CompletedTask; }
}

public class LogEmailSender : IEmailSender
{
    private readonly ILogger<LogEmailSender> _log;
    public LogEmailSender(ILogger<LogEmailSender> log) => _log = log;
    public Task SendAsync(string userId, string subject, string body, CancellationToken ct = default) { _log.LogInformation("[email] {User}: {Subject}", userId, subject); return Task.CompletedTask; }
}
