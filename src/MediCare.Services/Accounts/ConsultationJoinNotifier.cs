using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Accounts;

/// <summary>
/// Publishes a "waiting in the video room" notification to the other participant when the patient or doctor
/// joins an active online consultation near its scheduled time (15 minutes before start through 15 minutes
/// after the appointment ends). The notification links straight to the consultation room.
/// Reconnects get a fresh SignalR connection id, so a short per-room/role cooldown avoids sending duplicates
/// when one participant refreshes or automatically reconnects.
/// </summary>
public sealed class ConsultationJoinNotifier : IConsultationJoinNotifier
{
    public static readonly TimeSpan EarlyWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LateWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan DuplicateSuppressionWindow = TimeSpan.FromMinutes(5);

    // The notifier is scoped, while the clinic clock is a singleton; tying the cooldown table to the clock
    // instance lets all notifier instances in the app share it without leaking state between test clocks.
    private static readonly ConditionalWeakTable<IClinicClock, ConcurrentDictionary<(int AppointmentId, string JoinerRole), DateTime>> LastNotifiedByClock = new();

    private readonly INotificationFactory _factory;
    private readonly INotificationService _notifications;
    private readonly IPatientService _patients;
    private readonly IDoctorProfileService _doctors;
    private readonly IClinicClock _clock;
    private readonly ILogger<ConsultationJoinNotifier> _log;

    public ConsultationJoinNotifier(
        INotificationFactory factory,
        INotificationService notifications,
        IPatientService patients,
        IDoctorProfileService doctors,
        IClinicClock clock,
        ILogger<ConsultationJoinNotifier> log)
    {
        _factory = factory;
        _notifications = notifications;
        _patients = patients;
        _doctors = doctors;
        _clock = clock;
        _log = log;
    }

    public static bool IsWithinJoinWindow(AppointmentDto appointment, DateTime utcNow)
    {
        if (appointment.Mode != ConsultationMode.Online) return false;
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed)) return false;

        var end = appointment.EndUtc > appointment.StartUtc ? appointment.EndUtc : appointment.StartUtc;
        return utcNow >= appointment.StartUtc - EarlyWindow && utcNow <= end + LateWindow;
    }

    public async Task NotifyPeerAsync(AppointmentDto appointment, string joinerRole, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (joinerRole is not (Roles.Patient or Roles.Doctor)) return;
        var now = _clock.UtcNow;
        if (!IsWithinJoinWindow(appointment, now)) return;

        var lastNotified = LastNotifiedByClock.GetOrCreateValue(_clock);
        var key = (appointment.Id, joinerRole);
        var claimed = false;
        try
        {
            NotificationRequest? request = null;
            if (joinerRole == Roles.Patient)
            {
                var doctor = await _doctors.GetAsync(appointment.DoctorId, ct);
                if (doctor.Success && doctor.Data is not null && !string.IsNullOrWhiteSpace(doctor.Data.UserId))
                    request = _factory.ForConsultationWaiting(NotificationType.ConsultationPatientWaiting, appointment, doctor.Data.UserId);
            }
            else
            {
                var patient = await _patients.GetProfileAsync(appointment.PatientId, ct);
                if (patient.Success && patient.Data is not null && !string.IsNullOrWhiteSpace(patient.Data.UserId))
                    request = _factory.ForConsultationWaiting(NotificationType.ConsultationDoctorWaiting, appointment, patient.Data.UserId);
            }

            if (request is null) return;
            if (!TryClaimNotification(lastNotified, key, now)) return;
            claimed = true;
            await _notifications.PublishAsync(request, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (claimed) lastNotified.TryRemove(key, out _);
            throw;
        }
        catch (Exception ex)
        {
            if (claimed) lastNotified.TryRemove(key, out _);
            _log.LogWarning(ex, "Could not publish video-room waiting notification for appointment {AppointmentId}.", appointment.Id);
        }
    }

    // Only the first join of each role in the suppression window publishes; repeated JoinRoom calls/reconnects
    // for the same participant stay silent.
    private static bool TryClaimNotification(
        ConcurrentDictionary<(int AppointmentId, string JoinerRole), DateTime> lastNotified,
        (int AppointmentId, string JoinerRole) key,
        DateTime utcNow)
    {
        foreach (var entry in lastNotified)
        {
            if (utcNow - entry.Value >= DuplicateSuppressionWindow)
                lastNotified.TryRemove(entry.Key, out _);
        }

        if (lastNotified.TryGetValue(key, out var last) && utcNow - last < DuplicateSuppressionWindow)
            return false;

        lastNotified[key] = utcNow;
        return true;
    }
}
