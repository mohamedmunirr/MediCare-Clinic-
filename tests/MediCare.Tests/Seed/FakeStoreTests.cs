using MediCare.Data.Enums;
using MediCare.Data.Seed;
using MediCare.Services.Fakes;
using MediCare.Services.Registration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Seed;

public class FakeStoreTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Store_matches_demo_data()
    {
        var data = DemoData.Create(Now);
        var store = new FakeStore(Now);
        Assert.Equal(data.Doctors.Select(d => (d.Id, d.UserId, d.FullName, d.Status)), store.Doctors.Select(d => (d.Id, d.UserId, d.FullName, d.Status)));
        Assert.Equal(data.Patients.Select(p => (p.Id, p.UserId, p.IsActive)), store.Patients.Select(p => (p.Id, p.UserId, p.IsActive)));
        Assert.Equal(data.Appointments.Select(a => (a.Id, a.DoctorId, a.PatientId, a.StartUtc, a.Status)),
            store.Appointments.Select(a => (a.Id, a.DoctorId, a.PatientId, a.StartUtc, a.Status)));
        Assert.True(store.NextId > store.Appointments.Max(a => a.Id));
    }

    [Fact]
    public async Task Monthly_report_and_dashboard_compute_from_the_store()
    {
        var store = new FakeStore(Now);
        var points = await new FakeReportService(store).MonthlyAppointmentsAsync(2026);
        Assert.Equal(store.Appointments.Count(a => a.StartUtc.Year == 2026), points.Sum(p => p.Count));
        var completedFees = store.Appointments.Where(a => a.Status == AppointmentStatus.Completed).Sum(a => a.Fee);
        Assert.Equal(store.Appointments.Where(a => a.StartUtc.Year == 2026 && a.Status == AppointmentStatus.Completed).Sum(a => a.Fee), points.Sum(p => p.Revenue));
        var summary = await new FakeAdminService(store).GetSummaryAsync();
        Assert.Equal(store.Appointments.Count, summary.Appointments);
        Assert.Equal(6, summary.ActiveDoctors);
        Assert.Equal(1, summary.PendingDoctors);
        Assert.Equal(completedFees, summary.Revenue);
    }

    [Fact]
    public void Container_builds_the_store_with_the_parameterless_constructor()
    {
        var sp = new ServiceCollection().AddFakeStore().BuildServiceProvider();
        Assert.Equal(9, sp.GetRequiredService<FakeStore>().Doctors.Count);
    }
}
