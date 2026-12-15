using MediCare.Data.Enums;
using MediCare.Services.AdminManagement;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Services.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Admin;

public class AdminPeopleServiceTests
{
    private readonly FakeStore _store = new(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));

    private AdminPatientService Patients() => new(new FakePatientService(_store), Appointments(), Notifications(), NullLogger<AdminPatientService>.Instance);
    private FakeNotificationService Notifications() => new(_store, NullLogger<FakeNotificationService>.Instance);
    private FakeAppointmentService Appointments() => new(_store, new FakeAvailabilityService(_store));
    private AdminAppointmentService AdminAppointments() => new(Appointments(), new FakePatientService(_store), new FakeDoctorProfileService(_store),
        Notifications(), new ClinicClock(), NullLogger<AdminAppointmentService>.Instance);

    [Theory]
    [InlineData("hend", 12)]
    [InlineData("MC-000012", 12)]
    [InlineData("12", 12)]
    [InlineData("000 0007", 7)]
    public async Task Patient_search_by_name_id_or_phone(string q, int expectedId) =>
        Assert.Contains((await Patients().SearchAsync(q, null, 1, 20)).Items, r => r.Patient.Id == expectedId);

    [Fact]
    public async Task Page_past_the_end_shows_the_last_page()
    {
        var r = await Patients().SearchAsync(null, null, 99, 10);
        Assert.Equal(2, r.Page);
        Assert.Equal(4, r.Items.Count);
    }

    [Fact]
    public async Task Suspend_then_restore_patient_access()
    {
        var svc = Patients();
        Assert.True((await svc.SetAccessAsync(1, false, "dev-admin")).Success);
        Assert.False(_store.Patients.Single(p => p.Id == 1).IsActive);
        Assert.Equal(ErrorCodes.InvalidState, (await svc.SetAccessAsync(1, false, "dev-admin")).ErrorCode);
        Assert.True((await svc.SetAccessAsync(1, true, "dev-admin")).Success);
        Assert.Equal(1, (await svc.CountsAsync()).Suspended);   // patient 6 only
    }

    [Fact]
    public async Task Admin_cancel_keeps_reason_and_notifies_both_sides()
    {
        var appt = _store.Appointments.First(a => a.Status == AppointmentStatus.Confirmed);
        var patientUser = _store.Patients.Single(p => p.Id == appt.PatientId).UserId;
        var doctorUser = _store.Doctors.Single(d => d.Id == appt.DoctorId).UserId;

        var result = await AdminAppointments().CancelAsync(appt.Id, "  Doctor is ill ", "dev-admin");

        Assert.True(result.Success);
        Assert.Equal(AppointmentStatus.Cancelled, _store.Appointments.Single(a => a.Id == appt.Id).Status);
        Assert.Equal("Doctor is ill", _store.CancelReasons[appt.Id]);
        Assert.Contains(_store.Notifications, n => n.UserId == patientUser && n.Item.Type == NotificationType.AppointmentCancelled);
        Assert.Contains(_store.Notifications, n => n.UserId == doctorUser && n.Item.Type == NotificationType.AppointmentCancelled);
    }

    [Fact]
    public async Task Admin_cancel_needs_a_reason_and_an_open_appointment()
    {
        var svc = AdminAppointments();
        var open = _store.Appointments.First(a => a.Status == AppointmentStatus.Pending);
        Assert.Equal(ErrorCodes.Invalid, (await svc.CancelAsync(open.Id, " ", null)).ErrorCode);
        var done = _store.Appointments.First(a => a.Status == AppointmentStatus.Completed);
        Assert.Equal(ErrorCodes.InvalidState, (await svc.CancelAsync(done.Id, "x", null)).ErrorCode);
    }

    [Fact]
    public async Task Appointment_list_filters_and_swaps_a_reversed_range()
    {
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var r = await AdminAppointments().ListAsync(new AppointmentFilter(AppointmentStatus.Completed, to, from, null, 1, 100));
        Assert.NotEmpty(r.Items);
        Assert.All(r.Items, a => { Assert.Equal(AppointmentStatus.Completed, a.Status); Assert.InRange(a.StartUtc, from, to); });
    }
}
