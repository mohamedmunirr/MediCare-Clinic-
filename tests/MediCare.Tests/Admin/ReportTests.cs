using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Data.Seed;
using MediCare.Services.Admin;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Services.Infrastructure;
using MediCare.Tests.Helpers;
using MediCare.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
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
    public async Task Reports_use_cairo_year_and_month_boundaries_and_skip_cancelled_visits()
    {
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        await using var clinic = await MinimalClinicDb.CreateAsync();

        // Cairo is UTC+2 in winter: 22:30 UTC is 00:30 the next clinic day (and possibly the next month/year).
        var janVisit = Visit(clinic, 1, new DateTime(2025, 12, 31, 22, 30, 0, DateTimeKind.Utc));   // 2026-01-01 00:30 Cairo
        var febVisit = Visit(clinic, 2, new DateTime(2026, 1, 31, 22, 30, 0, DateTimeKind.Utc));   // 2026-02-01 00:30 Cairo
        var nextYear = Visit(clinic, 3, new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc));  // 2027-01-01 00:30 Cairo
        var prevYear = Visit(clinic, 4, new DateTime(2025, 12, 31, 21, 30, 0, DateTimeKind.Utc));  // 2025-12-31 23:30 Cairo
        var cancelled = Visit(clinic, 5, new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc), AppointmentStatus.Cancelled);

        clinic.Db.Appointments.AddRange(janVisit, febVisit, nextYear, prevYear, cancelled);
        await clinic.Db.SaveChangesAsync();
        clinic.Db.Payments.AddRange(
            Paid(clinic, janVisit, 100m),
            new Payment { AppointmentId = janVisit.Id, Amount = 50m, DueDateUtc = janVisit.StartUtc, Method = PaymentMethod.Cash, Status = PaymentStatus.Pending, Type = PaymentType.ConsultationFee },
            Paid(clinic, febVisit, 200m),
            Paid(clinic, nextYear, 300m),
            Paid(clinic, prevYear, 400m),
            Paid(clinic, cancelled, 999m));
        await clinic.Db.SaveChangesAsync();

        var reports = new ReportService(clinic.Db, clock);
        var monthly = await reports.MonthlyAppointmentsAsync(2026);

        Assert.Equal(12, monthly.Count);
        Assert.Equal(new MonthlyPoint(1, 1, 100m), monthly[0]);
        Assert.Equal(new MonthlyPoint(2, 1, 200m), monthly[1]);
        Assert.Equal(new MonthlyPoint(6, 1, 0m), monthly[5]);   // cancelled visit still counts; its paid row is ignored
        Assert.All(monthly.Where(m => m.Month is not (1 or 2 or 6)), m => Assert.Equal(new MonthlyPoint(m.Month, 0, 0m), m));

        var revenue = await reports.RevenueAsync(2026);
        Assert.Equal(300m, revenue.Paid);
        Assert.Equal(50m, revenue.Pending);
        Assert.Equal(new[] { new NamedAmount("Cardiology", 300m) }, revenue.BySpecialization);
    }

    [Fact]
    public async Task Fake_report_applies_the_same_cairo_boundaries_and_cancelled_filter()
    {
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        var store = new FakeStore(clock.UtcNow);
        store.Appointments.Clear();
        store.Payments.Clear();
        store.Appointments.Add(FakeVisit(1, new DateTime(2025, 12, 31, 22, 30, 0, DateTimeKind.Utc), AppointmentStatus.Completed));
        store.Appointments.Add(FakeVisit(2, new DateTime(2026, 1, 31, 22, 30, 0, DateTimeKind.Utc), AppointmentStatus.Confirmed));
        store.Appointments.Add(FakeVisit(3, new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc), AppointmentStatus.Completed));
        store.Appointments.Add(FakeVisit(4, new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc), AppointmentStatus.Cancelled));
        store.Payments.Add(new PaymentDto(1, 1, 100m, store.Appointments[0].StartUtc, store.Appointments[0].StartUtc, PaymentMethod.Cash, PaymentStatus.Paid, PaymentType.ConsultationFee));
        store.Payments.Add(new PaymentDto(2, 2, 200m, store.Appointments[1].StartUtc, null, PaymentMethod.Cash, PaymentStatus.Pending, PaymentType.ConsultationFee));
        store.Payments.Add(new PaymentDto(3, 3, 300m, store.Appointments[2].StartUtc, store.Appointments[2].StartUtc, PaymentMethod.Cash, PaymentStatus.Paid, PaymentType.ConsultationFee));
        store.Payments.Add(new PaymentDto(4, 4, 999m, store.Appointments[3].StartUtc, store.Appointments[3].StartUtc, PaymentMethod.Cash, PaymentStatus.Paid, PaymentType.ConsultationFee));

        var reports = new FakeReportService(store, clock);
        var monthly = await reports.MonthlyAppointmentsAsync(2026);
        Assert.Equal(12, monthly.Count);
        Assert.Equal(new MonthlyPoint(1, 1, 100m), monthly[0]);
        Assert.Equal(new MonthlyPoint(2, 1, 0m), monthly[1]);
        Assert.Equal(new MonthlyPoint(6, 1, 0m), monthly[5]);
        Assert.All(monthly.Where(m => m.Month is not (1 or 2 or 6)), m => Assert.Equal(0, m.Count));

        var revenue = await reports.RevenueAsync(2026);
        Assert.Equal(100m, revenue.Paid);
        Assert.Equal(200m, revenue.Pending);
    }

    [Fact]
    public async Task Demographics_use_the_cairo_clinic_date_not_the_utc_date()
    {
        // 22:30 UTC on 31 Dec 2026 is 00:30 on 1 Jan 2027 in Cairo.
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        await using var clinic = await MinimalClinicDb.CreateAsync(new DateOnly(2009, 1, 2));
        clinic.Db.PatientProfiles.Add(new PatientProfile
        {
            UserId = "pat-u2",
            User = new ApplicationUser { Id = "pat-u2", UserName = "p2", NormalizedUserName = "P2", Email = "p2@test", NormalizedEmail = "P2@TEST", FullName = "Second Patient" },
            Gender = "Male",
            DateOfBirth = new DateOnly(2009, 1, 1),
        });
        await clinic.Db.SaveChangesAsync();

        var reports = new ReportService(clinic.Db, clock);
        var d = await reports.DemographicsAsync();

        // On the UTC date (31 Dec 2026) both are 17 (Under 18); on the Cairo date (1 Jan 2027) the second turns 18.
        Assert.Equal(2, d.Patients);
        Assert.Contains(d.AgeBands, b => b.Name == "18-29" && b.Count == 1);
        Assert.Contains(d.AgeBands, b => b.Name == "Under 18" && b.Count == 1);
    }

    [Fact]
    public async Task Fake_demographics_use_the_cairo_clinic_date()
    {
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        var store = new FakeStore(clock.UtcNow);
        store.Patients.Clear();
        store.Patients.Add(new PatientProfileDto(1, "pat-1", "New Adult", "new.adult@example.test", null,
            new DateOnly(2009, 1, 1), null, null, null, true) { Gender = "Female" });

        var d = await new FakeReportService(store, clock).DemographicsAsync();

        Assert.Equal(1, d.Patients);
        Assert.Contains(d.AgeBands, b => b.Name == "18-29" && b.Count == 1);
    }

    [Fact]
    public async Task Report_api_defaults_to_the_cairo_clinic_year()
    {
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        var reports = new RecordingReportService();
        var controller = new AdminReportsController(reports, new FakeAdminService(new FakeStore(clock.UtcNow)), clock);

        var monthly = await controller.Monthly(null, default);
        Assert.IsType<OkObjectResult>(monthly);
        Assert.Equal(2027, reports.LastYear);

        var revenue = await controller.Revenue(null, default);
        Assert.IsType<OkObjectResult>(revenue);
        Assert.Equal(2027, reports.LastYear);
    }

    private static Appointment Visit(MinimalClinicDb clinic, int id, DateTime startUtc, AppointmentStatus status = AppointmentStatus.Completed) => new()
    {
        Id = id,
        BookingReference = "MC-" + (10000 + id),
        DoctorId = clinic.Doctor.Id,
        PatientId = clinic.Patient.Id,
        StartUtc = startUtc,
        EndUtc = startUtc.AddMinutes(30),
        Status = status,
        Type = AppointmentType.Consultation,
        Mode = ConsultationMode.InPerson,
        Fee = 400m,
    };

    private static Payment Paid(MinimalClinicDb clinic, Appointment appointment, decimal amount) => new()
    {
        AppointmentId = appointment.Id,
        Amount = amount,
        DueDateUtc = appointment.StartUtc,
        PaidAtUtc = appointment.StartUtc,
        Method = PaymentMethod.Cash,
        Status = PaymentStatus.Paid,
        Type = PaymentType.ConsultationFee,
    };

    private static AppointmentDto FakeVisit(int id, DateTime startUtc, AppointmentStatus status) =>
        new(id, "MC-" + (10000 + id), 1, "Dr. Salma Hassan", "Cardiology", 1, "Ahmed Mansour",
            startUtc, startUtc.AddMinutes(30), status, AppointmentType.Consultation, null, 450m, ConsultationMode.InPerson);

    private sealed class MinimalClinicDb : IAsyncDisposable
    {
        private MinimalClinicDb(SqliteConnection connection, ApplicationDbContext db, DoctorProfile doctor, PatientProfile patient)
        {
            Connection = connection;
            Db = db;
            Doctor = doctor;
            Patient = patient;
        }

        public SqliteConnection Connection { get; }
        public ApplicationDbContext Db { get; }
        public DoctorProfile Doctor { get; }
        public PatientProfile Patient { get; }

        public static async Task<MinimalClinicDb> CreateAsync(DateOnly? patientDob = null)
        {
            patientDob ??= new DateOnly(1990, 5, 4);
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options);
            await db.Database.EnsureCreatedAsync();

            var doctorUser = new ApplicationUser { Id = "doc-u", UserName = "doc@test", NormalizedUserName = "DOC@TEST", Email = "doc@test", NormalizedEmail = "DOC@TEST", FullName = "Dr Test" };
            var patientUser = new ApplicationUser { Id = "pat-u", UserName = "pat@test", NormalizedUserName = "PAT@TEST", Email = "pat@test", NormalizedEmail = "PAT@TEST", FullName = "Test Patient" };
            var specialization = new Specialization { Id = 1, Name = "Cardiology" };
            var doctor = new DoctorProfile { UserId = doctorUser.Id, User = doctorUser, City = "Cairo", ConsultationFee = 400m, Status = DoctorStatus.Approved, LicenseNumber = "LIC-1" };
            var patient = new PatientProfile { UserId = patientUser.Id, User = patientUser, Gender = "Female", DateOfBirth = patientDob };
            db.AddRange(doctorUser, patientUser, specialization, doctor, patient);
            await db.SaveChangesAsync();
            db.DoctorSpecializations.Add(new DoctorSpecialization { DoctorId = doctor.Id, SpecializationId = specialization.Id, IsPrimary = true });
            await db.SaveChangesAsync();
            return new MinimalClinicDb(connection, db, doctor, patient);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }

    private sealed class RecordingReportService : IReportService
    {
        public int LastYear { get; private set; }
        public Task<IReadOnlyList<MonthlyPoint>> MonthlyAppointmentsAsync(int year, CancellationToken ct = default)
        {
            LastYear = year;
            return Task.FromResult<IReadOnlyList<MonthlyPoint>>(Array.Empty<MonthlyPoint>());
        }
        public Task<IReadOnlyList<NamedCount>> TopSpecializationsAsync(int take, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NamedCount>>(Array.Empty<NamedCount>());
        public Task<IReadOnlyList<NamedCount>> TopDoctorsAsync(int take, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NamedCount>>(Array.Empty<NamedCount>());
        public Task<DemographicsDto> DemographicsAsync(CancellationToken ct = default) =>
            Task.FromResult(new DemographicsDto(0, Array.Empty<NamedCount>(), Array.Empty<NamedCount>()));
        public Task<RevenueReportDto> RevenueAsync(int year, CancellationToken ct = default)
        {
            LastYear = year;
            return Task.FromResult(new RevenueReportDto(year, 0m, 0m, Array.Empty<NamedAmount>()));
        }
        public Task<MediCare.Services.Contracts.Common.ServiceResult<byte[]>> ExportAsync(string format, int year, CancellationToken ct = default) =>
            throw new NotImplementedException();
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
