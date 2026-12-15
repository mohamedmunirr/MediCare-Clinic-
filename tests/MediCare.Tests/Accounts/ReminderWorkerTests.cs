using MediCare.Data.Enums;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Accounts;

// Owner: Malak. ReminderWorker with stub services (no database, no real clock).
public class ReminderWorkerTests
{
    private static AppointmentDto Appt(int id, int patientId, DateTime? start = null) => new(
        id, $"MC-{id:0000}", 1, "Dr. Salma Hassan", "Cardiology", patientId, "Ahmed Mansour",
        start ?? new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc),
        AppointmentStatus.Confirmed, AppointmentType.Consultation, null, 300m);

    private static (ReminderWorker Worker, StubAppointments Appts, StubPatients Patients, RecordingNotifications Notes, StubSettings Settings) Build(
        IEnumerable<AppointmentDto> due, int reminderHours = 24)
    {
        var appts = new StubAppointments(due);
        var patients = new StubPatients();
        var notes = new RecordingNotifications();
        var settings = new StubSettings(reminderHours);
        var services = new ServiceCollection()
            .AddSingleton<IAppointmentService>(appts)
            .AddSingleton<IPatientService>(patients)
            .AddSingleton<INotificationService>(notes)
            .AddSingleton<IClinicSettingsService>(settings)
            .AddSingleton<INotificationFactory, NotificationFactory>()
            .BuildServiceProvider();
        var worker = new ReminderWorker(services.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(), NullLogger<ReminderWorker>.Instance);
        return (worker, appts, patients, notes, settings);
    }

    [Fact]
    public async Task Sends_one_reminder_per_due_appointment_to_the_patients_user_and_marks_it_sent()
    {
        var (worker, appts, patients, notes, _) = Build(new[] { Appt(1, 5), Appt(2, 6) });
        patients.Users[5] = "pat-user-5";
        patients.Users[6] = "pat-user-6";

        var sent = await worker.RunOnceAsync();

        Assert.Equal(2, sent);
        Assert.Equal(new[] { "pat-user-5", "pat-user-6" }, notes.Published.Select(p => p.UserId).ToArray());
        Assert.All(notes.Published, p => Assert.Equal(NotificationType.AppointmentReminder, p.Type));
        Assert.Equal(new[] { 1, 2 }, appts.MarkedSent.ToArray());
    }

    [Fact]
    public async Task Reminder_text_uses_cairo_time_and_links_to_the_appointment()
    {
        var (worker, _, patients, notes, _) = Build(new[] { Appt(7, 5) });
        patients.Users[5] = "pat-user-5";

        await worker.RunOnceAsync();

        var n = Assert.Single(notes.Published);
        Assert.Equal("/Appointments/Details/7", n.Link);
        Assert.Contains("MC-0007", n.Body);
        Assert.Contains("Cairo time", n.Body);
    }

    [Fact]
    public async Task Does_not_remind_twice_when_the_appointment_is_returned_again()
    {
        var (worker, _, patients, notes, _) = Build(new[] { Appt(1, 5) });
        patients.Users[5] = "pat-user-5";

        await worker.RunOnceAsync();
        var second = await worker.RunOnceAsync();

        Assert.Equal(0, second);
        Assert.Single(notes.Published);
    }

    [Fact]
    public async Task Skips_and_marks_an_appointment_whose_patient_cannot_be_found()
    {
        var (worker, appts, _, notes, _) = Build(new[] { Appt(1, 99) });

        var sent = await worker.RunOnceAsync();

        Assert.Equal(0, sent);
        Assert.Empty(notes.Published);
        Assert.Equal(new[] { 1 }, appts.MarkedSent.ToArray());
    }

    [Fact]
    public async Task Uses_the_clinic_reminder_hours_as_the_window()
    {
        var (worker, appts, _, _, _) = Build(Array.Empty<AppointmentDto>(), reminderHours: 48);

        await worker.RunOnceAsync();

        Assert.Equal(TimeSpan.FromHours(48), appts.LastWindow);
    }

    [Fact]
    public async Task Falls_back_to_24_hours_when_the_settings_cannot_be_read()
    {
        var (worker, appts, _, _, settings) = Build(Array.Empty<AppointmentDto>());
        settings.Throw = true;

        await worker.RunOnceAsync();

        Assert.Equal(TimeSpan.FromHours(ReminderWorker.DefaultWindowHours), appts.LastWindow);
    }

    [Fact]
    public async Task One_failing_appointment_does_not_stop_the_others_and_is_retried_next_pass()
    {
        var (worker, _, patients, notes, _) = Build(new[] { Appt(1, 5), Appt(2, 6) });
        patients.Users[6] = "pat-user-6";
        patients.ThrowFor.Add(5);

        var first = await worker.RunOnceAsync();
        patients.ThrowFor.Clear();
        patients.Users[5] = "pat-user-5";
        var second = await worker.RunOnceAsync();

        Assert.Equal(1, first);    // appointment 2 went out
        Assert.Equal(1, second);   // appointment 1 was retried and sent; appointment 2 was not repeated
        Assert.Equal(new[] { "pat-user-6", "pat-user-5" }, notes.Published.Select(p => p.UserId).ToArray());
    }

    [Fact]
    public async Task A_failing_appointment_service_does_not_throw_out_of_the_worker()
    {
        var (worker, appts, _, _, _) = Build(Array.Empty<AppointmentDto>());
        appts.ThrowOnUpcoming = true;

        var sent = await worker.RunOnceAsync();

        Assert.Equal(0, sent);
    }

    // ---- stubs -------------------------------------------------------------------------------

    private sealed class StubAppointments : IAppointmentService
    {
        private readonly List<AppointmentDto> _due;
        public StubAppointments(IEnumerable<AppointmentDto> due) => _due = due.ToList();
        public List<int> MarkedSent { get; } = new();
        public TimeSpan? LastWindow { get; private set; }
        public bool ThrowOnUpcoming { get; set; }

        public Task<IReadOnlyList<AppointmentDto>> GetUpcomingAsync(TimeSpan window, CancellationToken ct = default)
        {
            LastWindow = window;
            if (ThrowOnUpcoming) throw new InvalidOperationException("boom");
            return Task.FromResult<IReadOnlyList<AppointmentDto>>(_due.ToList());
        }

        public Task<ServiceResult> MarkReminderSentAsync(int appointmentId, CancellationToken ct = default)
        {
            MarkedSent.Add(appointmentId);
            return Task.FromResult(ServiceResult.Ok());
        }

        public Task<ServiceResult<AppointmentDto>> BookAsync(BookAppointmentRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> CancelAsync(int appointmentId, int patientId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult<AppointmentDto>> RescheduleAsync(RescheduleRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> ConfirmAsync(int appointmentId, int doctorId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> RejectAsync(int appointmentId, int doctorId, string? reason, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> CompleteAsync(int appointmentId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> AdminCancelAsync(int appointmentId, string? reason, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult<AppointmentDto>> GetByIdAsync(int appointmentId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AppointmentDto>> GetForPatientAsync(int patientId, AppointmentStatus? status = null, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AppointmentDto>> GetForDoctorAsync(int doctorId, DateTime? fromUtc = null, DateTime? toUtc = null, AppointmentStatus? status = null, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PagedResult<AppointmentDto>> GetAllAsync(AppointmentFilter filter, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> HasRelationshipAsync(int doctorId, int patientId, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class StubPatients : IPatientService
    {
        public Dictionary<int, string> Users { get; } = new();
        public HashSet<int> ThrowFor { get; } = new();

        public Task<ServiceResult<PatientProfileDto>> GetProfileAsync(int patientId, CancellationToken ct = default)
        {
            if (ThrowFor.Contains(patientId)) throw new InvalidOperationException("database down");
            return Task.FromResult(Users.TryGetValue(patientId, out var userId)
                ? ServiceResult<PatientProfileDto>.Ok(new PatientProfileDto(patientId, userId, "Patient " + patientId, userId + "@example.test", "+201000000000", null, null, null, null, true))
                : ServiceResult<PatientProfileDto>.Fail(ErrorCodes.NotFound));
        }

        public Task<ServiceResult<PatientProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> UpdateProfileAsync(int patientId, UpdatePatientProfileRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> SetAccessAsync(int patientId, bool active, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PagedResult<PatientProfileDto>> SearchAsync(string? query, bool? active, int page = 1, int pageSize = 20, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class RecordingNotifications : INotificationService
    {
        public List<NotificationRequest> Published { get; } = new();

        public Task PublishAsync(NotificationRequest request, CancellationToken ct = default)
        {
            Published.Add(request);
            return Task.CompletedTask;
        }

        public Task<PagedResult<NotificationDto>> GetInboxAsync(string userId, NotificationFilter filter, CancellationToken ct = default) => throw new NotImplementedException();
        public Task MarkReadAsync(string userId, int notificationId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task MarkAllReadAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<int> UnreadCountAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<NotificationPreferenceDto> GetPreferencesAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task SetPreferencesAsync(string userId, NotificationPreferenceDto preferences, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class StubSettings : IClinicSettingsService
    {
        private readonly int _hours;
        public StubSettings(int hours) => _hours = hours;
        public bool Throw { get; set; }

        public Task<ClinicSettingsDto> GetAsync(CancellationToken ct = default) =>
            Throw ? throw new InvalidOperationException("settings unavailable")
                  : Task.FromResult(new ClinicSettingsDto("MediCare", 30, _hours, true, true, true, true));

        public Task<ServiceResult> SaveAsync(ClinicSettingsDto settings, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
