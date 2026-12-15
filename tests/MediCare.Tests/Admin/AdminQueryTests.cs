using MediCare.Data;
using MediCare.Data.Enums;
using MediCare.Data.Repositories;
using MediCare.Data.Seed;
using MediCare.Services.Accounts;
using MediCare.Services.Admin;
using MediCare.Services.AdminManagement;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Services.Implementations.Booking;
using MediCare.Services.Implementations.Doctors;
using MediCare.Services.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Admin;

// Owner: Ashraf (Day 8). The real admin services over the seeded demo database.
// Every test runs on in-memory SQLite. Set MEDICARE_TEST_SQLSERVER to a SQL Server connection string (no database name)
// and each test also runs on a fresh SQL Server database built by the real migration, e.g.
//   MEDICARE_TEST_SQLSERVER="Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True" dotnet test
public class AdminQueryTests
{
    private const string SqlServerVariable = "MEDICARE_TEST_SQLSERVER";

    public static IEnumerable<object[]> Providers()
    {
        yield return new object[] { "sqlite" };
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerVariable))) yield return new object[] { "sqlserver" };
    }

    [Theory, MemberData(nameof(Providers))]
    public async Task Reports_and_summary_match_the_fakes(string provider)
    {
        await using var db = await SeededDb.CreateAsync(provider);
        var now = DateTime.UtcNow;   // the seeder uses the real clock
        var real = new ReportService(db.Context);
        var fake = new FakeReportService(new FakeStore(now));

        Assert.Equal(await fake.MonthlyAppointmentsAsync(now.Year), await real.MonthlyAppointmentsAsync(now.Year));
        Assert.Equal(await fake.TopDoctorsAsync(5), await real.TopDoctorsAsync(5));
        Assert.Equal(await fake.TopSpecializationsAsync(4), await real.TopSpecializationsAsync(4));
        var rr = await real.RevenueAsync(now.Year);
        var fr = await fake.RevenueAsync(now.Year);
        Assert.Equal(fr.Paid, rr.Paid);
        Assert.Equal(fr.BySpecialization, rr.BySpecialization);
        Assert.Equal(await new FakeAdminService(new FakeStore(now)).GetSummaryAsync(), await new AdminService(db.Context).GetSummaryAsync());
    }

    [Theory, MemberData(nameof(Providers))]
    public async Task Specializations_add_reject_duplicates_and_protect_ones_in_use(string provider)
    {
        await using var db = await SeededDb.CreateAsync(provider);
        var svc = new SpecializationService(new UnitOfWork(db.Context));

        var added = await svc.AddAsync("  Neurology ");
        Assert.True(added.Success);
        Assert.Contains(await svc.ListAsync(), s => s.Id == added.Data && s.Name == "Neurology" && s.DoctorCount == 0);

        var duplicate = await svc.AddAsync("neurology");
        Assert.False(duplicate.Success);
        Assert.Equal(ErrorCodes.Invalid, duplicate.ErrorCode);

        var inUse = (await svc.ListAsync()).First(s => s.DoctorCount > 0);
        var refused = await svc.RemoveAsync(inUse.Id);
        Assert.Equal(ErrorCodes.InvalidState, refused.ErrorCode);

        Assert.True((await svc.RemoveAsync(added.Data)).Success);
        Assert.DoesNotContain(await svc.ListAsync(), s => s.Id == added.Data);
        Assert.Equal(ErrorCodes.NotFound, (await svc.RemoveAsync(added.Data)).ErrorCode);
    }

    [Theory, MemberData(nameof(Providers))]
    public async Task Clinic_settings_save_reload_and_validate(string provider)
    {
        await using var db = await SeededDb.CreateAsync(provider);
        var svc = new ClinicSettingsService(new UnitOfWork(db.Context));
        var wanted = new ClinicSettingsDto("MediCare Nasr City", 20, 12, true, false, true, true);

        Assert.True((await svc.SaveAsync(wanted)).Success);
        db.Context.ChangeTracker.Clear();   // read it back from the database, not the tracker
        Assert.Equal(wanted, await new ClinicSettingsService(new UnitOfWork(db.Context)).GetAsync());

        var bad = await svc.SaveAsync(wanted with { DefaultSlotMinutes = 1 });
        Assert.Equal(ErrorCodes.Invalid, bad.ErrorCode);
        db.Context.ChangeTracker.Clear();
        Assert.Equal(20, (await svc.GetAsync()).DefaultSlotMinutes);   // nothing saved on a validation error
    }

    [Theory, MemberData(nameof(Providers))]
    public async Task Admin_cancel_saves_status_and_reason_and_notifies_each_person_once(string provider)
    {
        await using var db = await SeededDb.CreateAsync(provider);
        var ctx = db.Context;
        var uow = new UnitOfWork(ctx);
        var clock = new ClinicClock();
        var store = new FakeStore(DateTime.UtcNow);
        var notifications = Notifications(ctx);
        var appointments = new AppointmentService(ctx, uow, new FakeAvailabilityService(store), new FakeWorkingHoursService(store),
            new AppointmentFactory(), notifications, new NotificationFactory(), clock, NullLogger<AppointmentService>.Instance);
        var admin = new AdminAppointmentService(appointments, new EfPatientService(ctx), new DoctorProfileService(uow), notifications, clock,
            NullLogger<AdminAppointmentService>.Instance);

        var target = await ctx.Appointments.AsNoTracking().Where(a => a.Status == AppointmentStatus.Pending).OrderBy(a => a.Id).FirstAsync();
        var before = await ctx.Notifications.CountAsync();

        Assert.True((await admin.CancelAsync(target.Id, "Doctor unavailable", "dev-admin")).Success);

        ctx.ChangeTracker.Clear();
        var saved = await ctx.Appointments.AsNoTracking().SingleAsync(a => a.Id == target.Id);
        Assert.Equal(AppointmentStatus.Cancelled, saved.Status);
        Assert.Equal("Doctor unavailable", saved.CancelReason);

        var sent = await ctx.Notifications.AsNoTracking().OrderBy(n => n.Id).Skip(before).ToListAsync();
        Assert.Equal(2, sent.Count);   // one for the patient, one for the doctor (it used to be four)
        Assert.All(sent, n => Assert.Contains("Cairo time", n.Body));
        Assert.All(sent, n => Assert.DoesNotContain("UTC", n.Body));

        var again = await admin.CancelAsync(target.Id, "Twice", "dev-admin");
        Assert.Equal(ErrorCodes.InvalidState, again.ErrorCode);
    }

    [Theory, MemberData(nameof(Providers))]
    public async Task Admin_appointment_list_filters_and_pages(string provider)
    {
        await using var db = await SeededDb.CreateAsync(provider);
        var uow = new UnitOfWork(db.Context);
        var store = new FakeStore(DateTime.UtcNow);
        var clock = new ClinicClock();
        var notifications = Notifications(db.Context);
        var appointments = new AppointmentService(db.Context, uow, new FakeAvailabilityService(store), new FakeWorkingHoursService(store),
            new AppointmentFactory(), notifications, new NotificationFactory(), clock, NullLogger<AppointmentService>.Instance);
        var admin = new AdminAppointmentService(appointments, new EfPatientService(db.Context), new DoctorProfileService(uow), notifications, clock,
            NullLogger<AdminAppointmentService>.Instance);

        var total = await db.Context.Appointments.CountAsync(a => a.Status == AppointmentStatus.Completed);
        var page = await admin.ListAsync(new AppointmentFilter(AppointmentStatus.Completed, Page: 1, PageSize: 20));
        Assert.Equal(total, page.Total);
        Assert.Equal(Math.Min(20, total), page.Items.Count);
        Assert.All(page.Items, a => Assert.Equal(AppointmentStatus.Completed, a.Status));

        var past = await admin.ListAsync(new AppointmentFilter(AppointmentStatus.Completed, Page: 999, PageSize: 20));
        Assert.Equal((int)Math.Ceiling(total / 20.0), past.Page);   // past the end shows the last page
    }

    private static EfNotificationService Notifications(ApplicationDbContext ctx) => new(ctx,
        new LogRealtimeNotifier(NullLogger<LogRealtimeNotifier>.Instance), new LogSmsSender(NullLogger<LogSmsSender>.Instance),
        new LogEmailSender(NullLogger<LogEmailSender>.Instance), NullLogger<EfNotificationService>.Instance);

    // One seeded database per test: SQLite in memory (EnsureCreated), or a new SQL Server database built by the real migration.
    private sealed class SeededDb : IAsyncDisposable
    {
        private SqliteConnection? _sqlite;
        public ApplicationDbContext Context { get; private set; } = null!;

        public static async Task<SeededDb> CreateAsync(string provider)
        {
            var db = new SeededDb();
            if (provider == "sqlite")
            {
                db._sqlite = new SqliteConnection("DataSource=:memory:");
                await db._sqlite.OpenAsync();
                db.Context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(db._sqlite).Options);
                await db.Context.Database.EnsureCreatedAsync();
            }
            else
            {
                var server = Environment.GetEnvironmentVariable(SqlServerVariable)!.TrimEnd(';');
                var connection = $"{server};Database=MediCareTest_{Guid.NewGuid():N}";
                db.Context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options);
                await db.Context.Database.MigrateAsync();   // the real InitialCreate migration, not EnsureCreated
            }
            await DbSeeder.SeedAsync(db.Context, includeDemoData: true);
            return db;
        }

        public async ValueTask DisposeAsync()
        {
            if (_sqlite is null) await Context.Database.EnsureDeletedAsync();
            await Context.DisposeAsync();
            if (_sqlite is not null) await _sqlite.DisposeAsync();
        }
    }
}
