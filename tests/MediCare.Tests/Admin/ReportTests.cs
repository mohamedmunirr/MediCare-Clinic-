using MediCare.Data;
using MediCare.Data.Seed;
using MediCare.Services.Admin;
using MediCare.Services.Fakes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Tests.Admin;

// The real ReportService over the seeded demo data must give the same numbers as FakeReportService over the same DemoData.
public class ReportTests : IAsyncLifetime
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private ApplicationDbContext _db = null!;
    private static readonly DateTime Now = DateTime.UtcNow;   // the seeder uses the real clock

    public async Task InitializeAsync()
    {
        await _conn.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conn).Options);
        await _db.Database.EnsureCreatedAsync();
        await DbSeeder.SeedAsync(_db, includeDemoData: true);
    }

    public async Task DisposeAsync() { await _db.DisposeAsync(); await _conn.DisposeAsync(); }

    [Fact]
    public async Task Real_and_fake_reports_agree()
    {
        var real = new ReportService(_db);
        var fake = new FakeReportService(new FakeStore(Now));
        var year = Now.Year;

        Assert.Equal(await fake.MonthlyAppointmentsAsync(year), await real.MonthlyAppointmentsAsync(year));
        Assert.Equal(await fake.TopDoctorsAsync(5), await real.TopDoctorsAsync(5));
        Assert.Equal(await fake.TopSpecializationsAsync(4), await real.TopSpecializationsAsync(4));

        var fd = await fake.DemographicsAsync();
        var rd = await real.DemographicsAsync();
        Assert.Equal(fd.Patients, rd.Patients);
        Assert.Equal(fd.Gender, rd.Gender);
        Assert.Equal(fd.AgeBands, rd.AgeBands);

        var fr = await fake.RevenueAsync(year);
        var rr = await real.RevenueAsync(year);
        Assert.Equal(fr.Paid, rr.Paid);
        Assert.Equal(fr.Pending, rr.Pending);
        Assert.Equal(fr.BySpecialization, rr.BySpecialization);

        var summary = await new AdminService(_db).GetSummaryAsync();
        Assert.Equal(await new FakeAdminService(new FakeStore(Now)).GetSummaryAsync(), summary);
    }

    [Fact]
    public void Age_bands_and_birthdays()
    {
        var today = new DateOnly(2026, 12, 1);
        Assert.Equal(28, ReportMath.Age(new DateOnly(1997, 12, 2), today));   // 29th birthday is tomorrow
        Assert.Equal(30, ReportMath.Age(new DateOnly(1996, 12, 1), today));
        Assert.Equal("Under 18", ReportMath.Band(17));
        Assert.Equal("18-29", ReportMath.Band(29));
        Assert.Equal("30-44", ReportMath.Band(30));
        Assert.Equal("60+", ReportMath.Band(60));
    }

    [Fact]
    public void Demographics_counts_missing_values_as_not_set()
    {
        var d = ReportMath.Demographics(new[]
        {
            new ReportMath.PersonRow("Female", new DateOnly(2000, 1, 1)),
            new ReportMath.PersonRow(null, null),
        }, new DateOnly(2026, 12, 1));
        Assert.Equal(2, d.Patients);
        Assert.Equal(new[] { "Female", "Not set" }, d.Gender.Select(g => g.Name));
        Assert.Equal(1, d.AgeBands.Single(b => b.Name == "Not set").Count);
    }
}
