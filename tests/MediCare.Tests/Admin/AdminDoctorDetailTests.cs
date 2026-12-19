using System.Reflection;
using MediCare.Data;
using MediCare.Data.Repositories;
using MediCare.Data.Seed;
using MediCare.Services.AdminManagement;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Services.Implementations.Doctors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Admin;

// Admin doctor review uses AdminDoctorDetailDto. Real and Fake must show the same demo contact/license data,
// while the public DoctorProfileDto stays free of those admin-only fields.
public class AdminDoctorDetailTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ApplicationDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        await DbSeeder.SeedAsync(_db, includeDemoData: true);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Real_and_fake_admin_doctor_details_match_for_every_seeded_doctor()
    {
        var store = new FakeStore(DateTime.UtcNow);
        var notifications = new FakeNotificationService(store, NullLogger<FakeNotificationService>.Instance);
        var real = new AdminDoctorService(new DoctorProfileService(new UnitOfWork(_db)), notifications, NullLogger<AdminDoctorService>.Instance);
        var fake = new AdminDoctorService(new FakeDoctorProfileService(store), notifications, NullLogger<AdminDoctorService>.Instance);

        foreach (var doctor in store.Doctors)
        {
            var realResult = await real.GetAsync(doctor.Id);
            var fakeResult = await fake.GetAsync(doctor.Id);

            Assert.True(realResult.Success, realResult.Message);
            Assert.True(fakeResult.Success, fakeResult.Message);
            var r = realResult.Data!;
            var f = fakeResult.Data!;

            // Fake seeded profiles do not carry the optional image path; every other public field and all admin fields match.
            Assert.Equal(r.Profile with { ImageUrl = null }, f.Profile);
            Assert.False(string.IsNullOrWhiteSpace(r.Email));
            Assert.False(string.IsNullOrWhiteSpace(r.Phone));
            Assert.False(string.IsNullOrWhiteSpace(r.LicenseNumber));
            Assert.Equal(r.Email, f.Email);
            Assert.Equal(r.Phone, f.Phone);
            Assert.Equal(r.LicenseNumber, f.LicenseNumber);
        }

        var doctorSix = (await real.GetAsync(6)).Data!;
        Assert.Equal("mariam.fathy@medicare.local", doctorSix.Email);
        Assert.Equal("+20 111 000 0006", doctorSix.Phone);
        Assert.Equal("LIC-55006", doctorSix.LicenseNumber);
    }

    [Fact]
    public async Task Unknown_doctor_is_not_found_for_admin_details()
    {
        var store = new FakeStore(DateTime.UtcNow);
        var notifications = new FakeNotificationService(store, NullLogger<FakeNotificationService>.Instance);
        var real = new AdminDoctorService(new DoctorProfileService(new UnitOfWork(_db)), notifications, NullLogger<AdminDoctorService>.Instance);
        var fake = new AdminDoctorService(new FakeDoctorProfileService(store), notifications, NullLogger<AdminDoctorService>.Instance);

        Assert.Equal(MediCare.Services.Contracts.Common.ErrorCodes.NotFound, (await real.GetAsync(999)).ErrorCode);
        Assert.Equal(MediCare.Services.Contracts.Common.ErrorCodes.NotFound, (await fake.GetAsync(999)).ErrorCode);
    }

    [Fact]
    public void Public_doctor_profile_dto_does_not_expose_admin_only_fields()
    {
        var publicFields = typeof(DoctorProfileDto).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("Email", publicFields);
        Assert.DoesNotContain("Phone", publicFields);
        Assert.DoesNotContain("LicenseNumber", publicFields);

        var adminFields = typeof(AdminDoctorDetailDto).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Profile", adminFields);
        Assert.Contains("Email", adminFields);
        Assert.Contains("Phone", adminFields);
        Assert.Contains("LicenseNumber", adminFields);
    }
}
