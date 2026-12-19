using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.AdminManagement;

// Owner: Ashraf. Works with the Fake and the real IDoctorProfileService alike, so it needs no Fake of its own.
public class AdminDoctorService : IAdminDoctorService
{
    private readonly IDoctorProfileService _doctors;
    private readonly INotificationService _notifications;
    private readonly ILogger<AdminDoctorService> _log;

    public AdminDoctorService(IDoctorProfileService doctors, INotificationService notifications, ILogger<AdminDoctorService> log)
    {
        _doctors = doctors;
        _notifications = notifications;
        _log = log;
    }

    public Task<IReadOnlyList<DoctorProfileDto>> ListAsync(DoctorStatus? status, string? search, CancellationToken ct = default) =>
        _doctors.ListForAdminAsync(status, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), ct);

    public Task<ServiceResult<AdminDoctorDetailDto>> GetAsync(int doctorId, CancellationToken ct = default) => _doctors.GetForAdminAsync(doctorId, ct);

    public async Task<ServiceResult<DoctorStatus>> ApplyAsync(int doctorId, DoctorAdminAction action, string? adminUserId, CancellationToken ct = default)
    {
        var found = await _doctors.GetAsync(doctorId, ct);
        if (!found.Success || found.Data is null) return ServiceResult<DoctorStatus>.Fail(ErrorCodes.NotFound);
        var doctor = found.Data;

        if (!DoctorStatusTransitions.TryGetTarget(doctor.Status, action, out var target))
            return ServiceResult<DoctorStatus>.Fail(ErrorCodes.InvalidState, $"This doctor is {doctor.Status.ToString().ToLowerInvariant()} and cannot be {Past(action)}.");

        var saved = await _doctors.SetStatusAsync(doctorId, target, ct);
        if (!saved.Success) return ServiceResult<DoctorStatus>.Fail(saved.ErrorCode ?? ErrorCodes.Invalid, saved.Message);

        // Ids and statuses only: no names, emails or phones in the logs.
        _log.LogInformation("Admin {AdminUserId} {AdminAction} doctor {DoctorId}: {FromStatus} -> {ToStatus}",
            adminUserId, action, doctorId, doctor.Status, target);

        var (type, title, body) = Message(action);
        await _notifications.PublishAsync(new NotificationRequest(doctor.UserId, type, title, body), ct);   // never throws by contract
        return ServiceResult<DoctorStatus>.Ok(target);
    }

    private static string Past(DoctorAdminAction a) => a switch
    {
        DoctorAdminAction.Approve => "approved",
        DoctorAdminAction.Reject => "rejected",
        DoctorAdminAction.Suspend => "suspended",
        _ => "reinstated"
    };

    private static (NotificationType, string, string) Message(DoctorAdminAction a) => a switch
    {
        DoctorAdminAction.Approve => (NotificationType.DoctorApproved, "Registration approved", "Your profile is now visible to patients."),
        DoctorAdminAction.Reject => (NotificationType.DoctorRejected, "Registration rejected", "Your registration was not approved. Contact the clinic for details."),
        DoctorAdminAction.Suspend => (NotificationType.DoctorSuspended, "Account suspended", "Your profile is hidden from patients until the clinic reinstates it."),
        _ => (NotificationType.DoctorApproved, "Account reinstated", "Your profile is visible to patients again.")
    };
}
