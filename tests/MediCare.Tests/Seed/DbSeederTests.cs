using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Data.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Tests.Seed;

// Runs the seeder against in-memory SQLite. SQL Server specifics (IDENTITY_INSERT, the migration) were checked by hand.
public class DbSeederTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly ApplicationDbContext _db;

    public DbSeederTests()
    {
        _conn.Open();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    [Fact]
    public async Task Reference_data_only_when_demo_is_off()
    {
        await DbSeeder.SeedAsync(_db, includeDemoData: false);
        Assert.Equal(3, await _db.Roles.CountAsync());
        Assert.Equal(4, await _db.Specializations.CountAsync());
        Assert.Equal(1, await _db.ClinicSettings.CountAsync());
        Assert.Equal(0, await _db.Users.CountAsync());
        Assert.Equal(0, await _db.Appointments.CountAsync());
    }

    [Fact]
    public async Task Demo_seed_matches_demo_data_and_is_idempotent()
    {
        await DbSeeder.SeedAsync(_db, includeDemoData: true);
        await DbSeeder.SeedAsync(_db, includeDemoData: true);

        var data = DemoData.Create(DateTime.UtcNow);
        Assert.Equal(1 + data.Doctors.Count + data.Patients.Count, await _db.Users.CountAsync());
        Assert.Equal(await _db.Users.CountAsync(), await _db.UserRoles.CountAsync());
        Assert.Equal(data.Doctors.Select(d => (d.Id, d.UserId)), await _db.DoctorProfiles.OrderBy(d => d.Id).Select(d => ValueTuple.Create(d.Id, d.UserId)).ToListAsync());
        Assert.Equal(data.Patients.Select(p => (p.Id, p.UserId)), await _db.PatientProfiles.OrderBy(p => p.Id).Select(p => ValueTuple.Create(p.Id, p.UserId)).ToListAsync());
        Assert.Equal(data.Appointments.Count, await _db.Appointments.CountAsync());
        Assert.Equal(data.Doctors.Count * 7, await _db.WorkingHourEntries.CountAsync());
        Assert.Equal(data.Appointments.Count(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.Completed),
            await _db.Payments.CountAsync());
        Assert.True(await _db.Users.AnyAsync(u => u.Id == DemoData.AdminUserId));
    }

    [Fact]
    public async Task Demo_password_verifies()
    {
        await DbSeeder.SeedAsync(_db, includeDemoData: true);
        var admin = await _db.Users.SingleAsync(u => u.Id == DemoData.AdminUserId);
        Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<ApplicationUser>().VerifyHashedPassword(admin, admin.PasswordHash!, DbSeeder.DemoPassword));
        Assert.Equal(DemoData.AdminEmail.ToUpperInvariant(), admin.NormalizedEmail);
    }
}
