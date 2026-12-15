using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Accounts;

/// <summary>
/// Owner: Malak. Every few minutes sends one reminder per confirmed appointment that starts inside the reminder window
/// (Clinic settings ReminderHours, 24 hours when the setting cannot be read).
/// It only uses the existing contracts: IAppointmentService.GetUpcomingAsync / MarkReminderSentAsync (Mohamed),
/// IPatientService (to find the patient's user id) and INotificationFactory + INotificationService.PublishAsync.
/// Whether the patient actually receives it (Reminder / InApp / Sms / Email preferences) is decided by the notification service.
/// Settings (all optional): Reminders:Enabled (true), Reminders:IntervalMinutes (10), Reminders:InitialDelaySeconds (30).
/// </summary>
public sealed class ReminderWorker : BackgroundService
{
    public const int DefaultWindowHours = 24;

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _config;
    private readonly ILogger<ReminderWorker> _log;

    // Appointment ids already reminded by this process. The real MarkReminderSentAsync is the durable guard;
    // this stops repeats if that call fails, or while the Fake appointment service (which never marks) is active.
    private readonly HashSet<int> _reminded = new();

    public ReminderWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<ReminderWorker> log)
    {
        _scopes = scopes;
        _config = config;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.GetValue("Reminders:Enabled", true))
        {
            _log.LogInformation("ReminderWorker is disabled (Reminders:Enabled = false).");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Clamp(_config.GetValue("Reminders:IntervalMinutes", 10), 1, 1440));
        var firstDelay = TimeSpan.FromSeconds(Math.Clamp(_config.GetValue("Reminders:InitialDelaySeconds", 30), 0, 3600));

        try
        {
            await Task.Delay(firstDelay, stoppingToken);
            using var timer = new PeriodicTimer(interval);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    /// <summary>One pass. Returns how many reminders were published. Never throws except for cancellation.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var sent = 0;
        try
        {
            using var scope = _scopes.CreateScope();
            var sp = scope.ServiceProvider;
            var appointments = sp.GetRequiredService<IAppointmentService>();
            var patients = sp.GetRequiredService<IPatientService>();
            var notifications = sp.GetRequiredService<INotificationService>();
            var factory = sp.GetRequiredService<INotificationFactory>();
            var settings = sp.GetRequiredService<IClinicSettingsService>();

            var hours = DefaultWindowHours;
            try { hours = Math.Clamp((await settings.GetAsync(ct)).ReminderHours, 1, 168); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { _log.LogWarning(ex, "Could not read the reminder window; using {Hours} hours.", DefaultWindowHours); }

            var due = await appointments.GetUpcomingAsync(TimeSpan.FromHours(hours), ct);
            var dueIds = due.Select(a => a.Id).ToHashSet();

            foreach (var a in due)
            {
                ct.ThrowIfCancellationRequested();
                if (!_reminded.Add(a.Id)) continue;

                try
                {
                    var patient = await patients.GetProfileAsync(a.PatientId, ct);
                    if (!patient.Success || patient.Data is null)
                    {
                        // A missing patient will not appear later, so mark it to avoid retrying forever.
                        _log.LogWarning("Reminder skipped: patient {PatientId} of appointment {AppointmentId} was not found.", a.PatientId, a.Id);
                        await appointments.MarkReminderSentAsync(a.Id, ct);
                        continue;
                    }

                    await notifications.PublishAsync(factory.ForAppointment(NotificationType.AppointmentReminder, a, patient.Data.UserId), ct);
                    await appointments.MarkReminderSentAsync(a.Id, ct);
                    sent++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Reminder failed for appointment {AppointmentId}; it will be retried on the next pass.", a.Id);
                    _reminded.Remove(a.Id);
                }
            }

            _reminded.IntersectWith(dueIds);   // forget appointments that left the window
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _log.LogError(ex, "Reminder pass failed.");
        }
        return sent;
    }
}
