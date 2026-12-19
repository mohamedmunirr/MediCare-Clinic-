using MediCare.Data.Enums;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Accounts;

// "Waiting in the video room" notices: both directions, only around the appointment time, never duplicated.
public class ConsultationJoinNotifierTests
{
    private static readonly DateTime StartUtc = new(2026, 12, 17, 17, 0, 0, DateTimeKind.Utc);

    private static AppointmentDto Appointment(
        int id,
        ConsultationMode mode = ConsultationMode.Online,
        AppointmentStatus status = AppointmentStatus.Confirmed) =>
        new(id, $"MC-{id:000000}", 1, "Dr. Salma Hassan", "Cardiology", 2, "Lisa Holloway",
            StartUtc, StartUtc.AddMinutes(30), status, AppointmentType.Consultation, null, 450m, mode);

    private static (ConsultationJoinNotifier Notifier, StubClock Clock, RecordingNotifications Notes) Build(
        string? doctorUserId = "doc-user-1", string? patientUserId = "pat-user-2")
    {
        var clock = new StubClock { UtcNow = StartUtc.AddMinutes(-10) };
        var notes = new RecordingNotifications();
        var notifier = new ConsultationJoinNotifier(
            new NotificationFactory(),
            notes,
            new StubPatients(patientUserId),
            new StubDoctors(doctorUserId),
            clock,
            NullLogger<ConsultationJoinNotifier>.Instance);
        return (notifier, clock, notes);
    }

    [Fact]
    public async Task Patient_joining_ten_minutes_early_notifies_the_doctor_with_the_room_link()
    {
        var (notifier, _, notes) = Build();

        await notifier.NotifyPeerAsync(Appointment(601), Roles.Patient);

        var note = Assert.Single(notes.Published);
        Assert.Equal("doc-user-1", note.UserId);
        Assert.Equal(NotificationType.ConsultationPatientWaiting, note.Type);
        Assert.Equal("Patient is waiting in the video room", note.Title);
        Assert.Contains("Lisa Holloway", note.Body);
        Assert.Contains("MC-000601", note.Body);
        Assert.Contains("Cairo time", note.Body);
        Assert.Equal("/Consultations/Room/601", note.Link);
    }

    [Fact]
    public async Task Doctor_joining_ten_minutes_early_notifies_the_patient_with_the_room_link()
    {
        var (notifier, _, notes) = Build();

        await notifier.NotifyPeerAsync(Appointment(602), Roles.Doctor);

        var note = Assert.Single(notes.Published);
        Assert.Equal("pat-user-2", note.UserId);
        Assert.Equal(NotificationType.ConsultationDoctorWaiting, note.Type);
        Assert.Equal("Doctor is waiting in the video room", note.Title);
        Assert.Contains("Dr. Salma Hassan", note.Body);
        Assert.Contains("Cairo time", note.Body);
        Assert.Equal("/Consultations/Room/602", note.Link);
    }

    [Theory]
    [InlineData(-16)]   // too early (window opens 15 minutes before start)
    [InlineData(46)]    // too late (window closes 15 minutes after the 30-minute visit ends)
    public async Task Join_outside_the_appointment_window_is_silent(int minutesFromStart)
    {
        var (notifier, clock, notes) = Build();
        clock.UtcNow = StartUtc.AddMinutes(minutesFromStart);

        await notifier.NotifyPeerAsync(Appointment(603), Roles.Patient);

        Assert.Empty(notes.Published);
    }

    [Fact]
    public async Task Join_after_the_visit_started_and_before_the_late_window_closes_still_notifies()
    {
        var (notifier, clock, notes) = Build();
        clock.UtcNow = StartUtc.AddMinutes(40);   // 10 minutes after the visit ends

        await notifier.NotifyPeerAsync(Appointment(604), Roles.Doctor);

        Assert.Single(notes.Published);
    }

    [Theory]
    [InlineData(ConsultationMode.InPerson, AppointmentStatus.Confirmed)]
    [InlineData(ConsultationMode.Online, AppointmentStatus.Cancelled)]
    [InlineData(ConsultationMode.Online, AppointmentStatus.Completed)]
    public async Task Inactive_or_in_clinic_visits_never_notify(ConsultationMode mode, AppointmentStatus status)
    {
        var (notifier, _, notes) = Build();

        await notifier.NotifyPeerAsync(Appointment(605, mode, status), Roles.Patient);

        Assert.Empty(notes.Published);
    }

    [Fact]
    public async Task Repeated_join_and_reconnect_within_cooldown_publish_only_once_per_role()
    {
        var (notifier, clock, notes) = Build();

        await notifier.NotifyPeerAsync(Appointment(606), Roles.Patient);
        await notifier.NotifyPeerAsync(Appointment(606), Roles.Patient);
        clock.UtcNow = StartUtc.AddMinutes(-8);
        await notifier.NotifyPeerAsync(Appointment(606), Roles.Patient);
        Assert.Single(notes.Published);

        // The doctor joining is a different direction and still notifies the patient.
        await notifier.NotifyPeerAsync(Appointment(606), Roles.Doctor);
        Assert.Equal(2, notes.Published.Count);

        // After the suppression window expires, a new join can notify again.
        clock.UtcNow = StartUtc.AddMinutes(-3);
        await notifier.NotifyPeerAsync(Appointment(606), Roles.Patient);
        Assert.Equal(3, notes.Published.Count);
    }

    [Fact]
    public async Task Missing_profile_or_unknown_role_is_safe_and_does_not_publish()
    {
        var (noDoctor, _, noDoctorNotes) = Build(doctorUserId: null);
        await noDoctor.NotifyPeerAsync(Appointment(607), Roles.Patient);
        Assert.Empty(noDoctorNotes.Published);

        var (notifier, _, notes) = Build();
        await notifier.NotifyPeerAsync(Appointment(607), Roles.Admin);
        Assert.Empty(notes.Published);
    }

    [Fact]
    public async Task Publish_failure_never_throws_and_allows_a_later_retry()
    {
        var (notifier, _, notes) = Build();
        notes.Throw = true;

        await notifier.NotifyPeerAsync(Appointment(608), Roles.Patient);
        Assert.Empty(notes.Published);

        notes.Throw = false;
        await notifier.NotifyPeerAsync(Appointment(608), Roles.Patient);
        Assert.Single(notes.Published);
    }

    private sealed class StubClock : IClinicClock
    {
        public DateTime UtcNow { get; set; }
        public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;
        public DateTime ToClinicTime(DateTime utc) => utc;
        public DateOnly ClinicDate(DateTime utc) => DateOnly.FromDateTime(utc);
        public DateTime ToUtc(DateTime clinicLocal) => clinicLocal;
        public DateTime ToUtc(DateOnly clinicDate, TimeSpan clinicTime) => clinicDate.ToDateTime(TimeOnly.FromTimeSpan(clinicTime), DateTimeKind.Utc);
    }

    private sealed class RecordingNotifications : INotificationService
    {
        public List<NotificationRequest> Published { get; } = new();
        public bool Throw { get; set; }

        public Task PublishAsync(NotificationRequest request, CancellationToken ct = default)
        {
            if (Throw) throw new InvalidOperationException("notification store unavailable");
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

    private sealed class StubPatients : IPatientService
    {
        private readonly string? _userId;
        public StubPatients(string? userId) => _userId = userId;

        public Task<ServiceResult<PatientProfileDto>> GetProfileAsync(int patientId, CancellationToken ct = default) =>
            Task.FromResult(_userId is null
                ? ServiceResult<PatientProfileDto>.Fail(ErrorCodes.NotFound)
                : ServiceResult<PatientProfileDto>.Ok(new PatientProfileDto(patientId, _userId, "Lisa Holloway",
                    "lisa@example.test", "+201000000002", null, "A-", "Latex", null, true)));

        public Task<ServiceResult<PatientProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> UpdateProfileAsync(int patientId, UpdatePatientProfileRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> SetAccessAsync(int patientId, bool active, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PagedResult<PatientProfileDto>> SearchAsync(string? query, bool? active, int page = 1, int pageSize = 20, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class StubDoctors : IDoctorProfileService
    {
        private readonly string? _userId;
        public StubDoctors(string? userId) => _userId = userId;

        public Task<ServiceResult<DoctorProfileDto>> GetAsync(int doctorId, CancellationToken ct = default) =>
            Task.FromResult(_userId is null
                ? ServiceResult<DoctorProfileDto>.Fail(ErrorCodes.NotFound)
                : ServiceResult<DoctorProfileDto>.Ok(new DoctorProfileDto(doctorId, _userId, "Dr. Salma Hassan", 1,
                    "Cardiology", "Mansoura", null, null, 450m, 30, DoctorStatus.Approved, 10)));

        public Task<ServiceResult<AdminDoctorDetailDto>> GetForAdminAsync(int doctorId, CancellationToken ct = default) =>
            Task.FromResult(ServiceResult<AdminDoctorDetailDto>.Fail(ErrorCodes.NotFound));

        public Task<ServiceResult<int>> CreatePendingAsync(CreateDoctorProfileRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> SetStatusAsync(int doctorId, DoctorStatus status, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> IsApprovedAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult<DoctorProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> UpdateAsync(int doctorId, UpdateDoctorProfileRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<DoctorProfileDto>> ListForAdminAsync(DoctorStatus? status = null, string? search = null, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
