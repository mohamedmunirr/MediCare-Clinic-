using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.AdminManagement;

// Owner: Ashraf
public class AdminPatientService : IAdminPatientService
{
    public const int MaxPageSize = 100;
    private readonly IPatientService _patients;
    private readonly IAppointmentService _appointments;
    private readonly INotificationService _notifications;
    private readonly ILogger<AdminPatientService> _log;

    public AdminPatientService(IPatientService patients, IAppointmentService appointments, INotificationService notifications, ILogger<AdminPatientService> log)
    {
        _patients = patients;
        _appointments = appointments;
        _notifications = notifications;
        _log = log;
    }

    public async Task<PagedResult<AdminPatientRow>> SearchAsync(string? query, bool? active, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        query = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        var result = await _patients.SearchAsync(query, active, page, pageSize, ct);
        var last = AdminAppointmentService.LastPage(result.Total, pageSize);
        if (page > last) result = await _patients.SearchAsync(query, active, last, pageSize, ct);   // page past the end: show the last one
        var rows = new List<AdminPatientRow>(result.Items.Count);
        foreach (var p in result.Items)
        {
            // Visits = completed appointments. One call per row on a page of at most MaxPageSize rows.
            var done = await _appointments.GetForPatientAsync(p.Id, AppointmentStatus.Completed, ct);
            rows.Add(new AdminPatientRow(p, done.Count));
        }
        return new PagedResult<AdminPatientRow>(rows, result.Total, result.Page, result.PageSize);
    }

    public async Task<AdminPatientCounts> CountsAsync(CancellationToken ct = default)
    {
        var all = await _patients.SearchAsync(null, null, 1, 1, ct);
        var active = await _patients.SearchAsync(null, true, 1, 1, ct);
        return new AdminPatientCounts(all.Total, active.Total, all.Total - active.Total);
    }

    public async Task<ServiceResult> SetAccessAsync(int patientId, bool active, string? adminUserId, CancellationToken ct = default)
    {
        var found = await _patients.GetProfileAsync(patientId, ct);
        if (!found.Success || found.Data is null) return ServiceResult.Fail(ErrorCodes.NotFound);
        if (found.Data.IsActive == active)
            return ServiceResult.Fail(ErrorCodes.InvalidState, active ? "This patient already has access." : "This patient is already suspended.");

        var saved = await _patients.SetAccessAsync(patientId, active, ct);
        if (!saved.Success) return saved;

        _log.LogInformation("Admin {AdminUserId} {AdminAction} patient {PatientId}", adminUserId, active ? "RestoreAccess" : "SuspendAccess", patientId);
        await _notifications.PublishAsync(new NotificationRequest(found.Data.UserId, NotificationType.System,
            active ? "Access restored" : "Access suspended",
            active ? "You can book appointments again." : "Your account is suspended. Contact the clinic for details."), ct);
        return ServiceResult.Ok();
    }
}
