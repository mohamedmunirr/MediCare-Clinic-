using MediCare.Data.Enums;
using MediCare.Data.Seed;

namespace MediCare.Tests.Seed;

public class DemoDataTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Has_expected_people_and_sequential_ids()
    {
        var d = DemoData.Create(Now);
        Assert.Equal(new[] { 1, 2, 3, 4 }, d.Specializations.Select(x => x.Id));
        Assert.Equal(Enumerable.Range(1, 9), d.Doctors.Select(x => x.Id));
        Assert.Equal(Enumerable.Range(1, 14), d.Patients.Select(x => x.Id));
        Assert.Equal(Enumerable.Range(1, d.Appointments.Count), d.Appointments.Select(x => x.Id));
        Assert.Equal(DoctorStatus.Pending, d.Doctors.Single(x => x.Id == 7).Status);
        Assert.Equal(DoctorStatus.Rejected, d.Doctors.Single(x => x.Id == 8).Status);
        Assert.Equal(DoctorStatus.Suspended, d.Doctors.Single(x => x.Id == 9).Status);
        Assert.False(d.Patients.Single(x => x.Id == 6).IsActive);
    }

    [Fact]
    public void Emails_and_user_ids_are_unique()
    {
        var d = DemoData.Create(Now);
        var emails = d.Doctors.Select(x => x.Email).Concat(d.Patients.Select(x => x.Email)).Append(DemoData.AdminEmail).ToList();
        Assert.Equal(emails.Count, emails.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var ids = d.Doctors.Select(x => x.UserId).Concat(d.Patients.Select(x => x.UserId)).Append(DemoData.AdminUserId).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void Respects_the_filtered_unique_index_on_doctor_and_start()
    {
        var active = new[] { AppointmentStatus.Pending, AppointmentStatus.Confirmed, AppointmentStatus.Completed };
        var rows = DemoData.Create(Now).Appointments.Where(a => active.Contains(a.Status)).ToList();
        Assert.Equal(rows.Count, rows.Select(a => (a.DoctorId, a.StartUtc)).Distinct().Count());
    }

    [Fact]
    public void Past_demo_appointments_are_trimmed_to_three_rows()
    {
        var data = DemoData.Create(Now);
        var past = data.Appointments.Where(a => a.StartUtc < Now.Date).OrderBy(a => a.Id).ToList();
        Assert.Equal(new[] { 6, 7, 8 }, past.Select(a => a.Id));
        Assert.Equal(AppointmentStatus.Completed, past[0].Status);
        Assert.Equal(AppointmentStatus.Cancelled, past[1].Status);
        Assert.Equal(AppointmentStatus.Completed, past[2].Status);
        var extra = past[2];
        Assert.Equal((1, 1), (extra.DoctorId, extra.PatientId));
        Assert.Equal(ConsultationMode.InPerson, extra.Mode);
        Assert.All(data.Patients, p =>
            Assert.True(data.Appointments.Count(a => a.PatientId == p.Id && a.StartUtc < Now.Date.AddDays(1)) <= 10,
                $"Patient {p.Id} has more than 10 past demo appointments"));
    }

    [Fact]
    public void Future_demo_appointments_are_the_five_crafted_visits()
    {
        var data = DemoData.Create(Now);
        var future = data.Appointments.Where(a => a.StartUtc >= Now.Date).ToList();
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, future.Select(a => a.Id));
        Assert.All(future, a => Assert.True(a.DoctorId <= 6, "only approved doctors get appointments"));
        Assert.All(future, a => Assert.Contains(a.Status, new[] { AppointmentStatus.Pending, AppointmentStatus.Confirmed }));
        Assert.All(future, a => Assert.NotEqual(6, a.PatientId));
    }

    [Fact]
    public void Same_day_gives_the_same_data()
    {
        var a = DemoData.Create(Now).Appointments;
        var b = DemoData.Create(Now.AddHours(-5)).Appointments;
        Assert.Equal(a, b);
    }

    [Theory]
    [InlineData(AppointmentStatus.Completed, PaymentStatus.Paid)]
    [InlineData(AppointmentStatus.Pending, PaymentStatus.Pending)]
    [InlineData(AppointmentStatus.Confirmed, PaymentStatus.Pending)]
    public void Payment_follows_appointment_status(AppointmentStatus status, PaymentStatus expected)
    {
        var appt = DemoData.Create(Now).Appointments.First(a => a.Status == status);
        var payment = DemoData.PaymentFor(appt);
        Assert.NotNull(payment);
        Assert.Equal(expected, payment!.Status);
        Assert.Equal(appt.Fee, payment.Amount);
        Assert.Equal(expected == PaymentStatus.Paid, payment.PaidAtUtc is not null);
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.Rejected)]
    public void No_payment_for_cancelled_or_rejected(AppointmentStatus status)
    {
        var appt = new DemoAppointment(99, 1, 1, Now.AddDays(1), 30, status, AppointmentType.Consultation,
            "Test", 450m, "Not going ahead");
        Assert.Null(DemoData.PaymentFor(appt));
    }
}
