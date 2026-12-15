using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.AdminManagement;

// Owner: Ashraf
public class AdminAppointmentService : IAdminAppointmentService
{
    public const int MaxPageSize = 100;
    public const int MaxReasonLength = 500;   // Appointments.CancelReason is nvarchar(500)

    private readonly IAppointmentService _appointments;
    private readonly IPatientService _patients;
    private readonly IDoctorProfileService _doctors;
    private readonly INotificationService _notifications;
    private readonly IClinicClock _clock;
    private readonly ILogger<AdminAppointmentService> _log;

    public AdminAppointmentService(IAppointmentService appointments, IPatientService patients, IDoctorProfileService doctors,
        INotificationService notifications, IClinicClock clock, ILogger<AdminAppointmentService> log)
    {
        _clock = clock;
        _appointments = appointments;
        _patients = patients;
        _doctors = doctors;
        _notifications = notifications;
        _log = log;
    }

    public async Task<PagedResult<AppointmentDto>> ListAsync(AppointmentFilter f, CancellationToken ct = default)
    {
        var from = f.FromUtc;
        var to = f.ToUtc;
        if (from is DateTime a && to is DateTime b && a > b) (from, to) = (b, a);   // swapped range: be forgiving
        var clean = f with
        {
            FromUtc = from,
            ToUtc = to,
            Search = string.IsNullOrWhiteSpace(f.Search) ? null : f.Search.Trim(),
            Page = Math.Max(1, f.Page),
            PageSize = Math.Clamp(f.PageSize, 1, MaxPageSize)
        };
        var result = await _appointments.GetAllAsync(clean, ct);
        var last = LastPage(result.Total, clean.PageSize);
        return clean.Page > last ? await _appointments.GetAllAsync(clean with { Page = last }, ct) : result;   // page past the end: show the last one
    }

    internal static int LastPage(int total, int pageSize) => Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));

    public async Task<ServiceResult> CancelAsync(int appointmentId, string reason, string? adminUserId, CancellationToken ct = default)
    {
        reason = reason?.Trim() ?? "";
        if (reason.Length == 0) return ServiceResult.Fail(ErrorCodes.Invalid, "Enter a reason for the cancellation.");
        if (reason.Length > MaxReasonLength) return ServiceResult.Fail(ErrorCodes.Invalid, $"Keep the reason under {MaxReasonLength} characters.");

        var found = await _appointments.GetByIdAsync(appointmentId, ct);
        if (!found.Success || found.Data is null) return ServiceResult.Fail(ErrorCodes.NotFound);
        var appt = found.Data;
        if (appt.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
            return ServiceResult.Fail(ErrorCodes.InvalidState, $"This appointment is {appt.Status.ToString().ToLowerInvariant()} and cannot be cancelled.");

        var saved = await _appointments.AdminCancelAsync(appointmentId, reason, ct);   // the service stores the reason in CancelReason
        if (!saved.Success) return saved;

        _log.LogInformation("Admin {AdminUserId} {AdminAction} appointment {AppointmentId}", adminUserId, "Cancel", appointmentId);

        // Users always read clinic (Cairo) time, never UTC.
        var when = _clock.ToClinicTime(appt.StartUtc).ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " (Cairo time)";
        var patient = await _patients.GetProfileAsync(appt.PatientId, ct);
        if (patient.Data is not null)
            await _notifications.PublishAsync(new NotificationRequest(patient.Data.UserId, NotificationType.AppointmentCancelled,
                "Appointment cancelled", $"The clinic cancelled your visit with {appt.DoctorName} on {when}. Reason: {reason}"), ct);
        var doctor = await _doctors.GetAsync(appt.DoctorId, ct);
        if (doctor.Data is not null)
            await _notifications.PublishAsync(new NotificationRequest(doctor.Data.UserId, NotificationType.AppointmentCancelled,
                "Appointment cancelled", $"The clinic cancelled {appt.BookingReference} on {when}. Reason: {reason}"), ct);
        return ServiceResult.Ok();
    }
}
