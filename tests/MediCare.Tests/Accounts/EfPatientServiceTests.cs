using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Tests.Accounts;

public class EfPatientServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ApplicationDbContext _db = null!;
    private EfPatientService _service = null!;
    private const string UserId = "patient-test-1";

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        _db.Users.Add(new ApplicationUser
        {
            Id = UserId, UserName = "patient@example.test", NormalizedUserName = "PATIENT@EXAMPLE.TEST",
            Email = "patient@example.test", NormalizedEmail = "PATIENT@EXAMPLE.TEST", FullName = "Patient Test",
            PhoneNumber = "+201001234567", SecurityStamp = Guid.NewGuid().ToString()
        });
        _db.PatientProfiles.Add(new PatientProfile
        {
            Id = 1, UserId = UserId, DateOfBirth = new DateOnly(1995, 4, 10), Gender = "Female",
            BloodType = "O+", Allergies = "Penicillin", MedicalHistory = "Asthma", IsActive = true
        });
        await _db.SaveChangesAsync();
        _service = new EfPatientService(_db);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task GetByUserId_returns_profile_and_gender()
    {
        var result = await _service.GetByUserIdAsync(UserId);
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("Female", result.Data!.Gender);
        Assert.Equal("Penicillin", result.Data.Allergies);
        Assert.Equal("Asthma", result.Data.MedicalHistory);
    }

    [Fact]
    public async Task UpdateProfile_updates_user_and_patient_fields()
    {
        var request = new UpdatePatientProfileRequest("Updated Patient", "+201111222333", new DateOnly(1996, 5, 12),
            "A+", "Latex", "No known chronic conditions") { Gender = "Other" };
        var result = await _service.UpdateProfileAsync(1, request);

        Assert.True(result.Success);
        var profile = await _db.PatientProfiles.Include(x => x.User).SingleAsync(x => x.Id == 1);
        Assert.Equal("Updated Patient", profile.User.FullName);
        Assert.Equal("+201111222333", profile.User.PhoneNumber);
        Assert.Equal("Other", profile.Gender);
        Assert.Equal("Latex", profile.Allergies);
        Assert.Equal("No known chronic conditions", profile.MedicalHistory);
    }

    [Fact]
    public async Task Search_filters_active_and_matches_phone_digits_with_paging()
    {
        _db.Users.Add(new ApplicationUser
        {
            Id = "patient-test-2", UserName = "second@example.test", NormalizedUserName = "SECOND@EXAMPLE.TEST",
            Email = "second@example.test", NormalizedEmail = "SECOND@EXAMPLE.TEST", FullName = "Second Patient",
            PhoneNumber = "+201222333444", SecurityStamp = Guid.NewGuid().ToString()
        });
        _db.PatientProfiles.Add(new PatientProfile { Id = 2, UserId = "patient-test-2", IsActive = false, Gender = "Male" });
        await _db.SaveChangesAsync();

        var result = await _service.SearchAsync("1234567", active: true, page: 1, pageSize: 1);
        Assert.Equal(1, result.Total);
        Assert.Single(result.Items);
        Assert.Equal("Female", result.Items[0].Gender);

        var inactive = await _service.SearchAsync(null, active: false);
        Assert.Single(inactive.Items);
        Assert.Equal("Male", inactive.Items[0].Gender);
    }

    [Fact]
    public async Task SetAccess_changes_active_state_and_missing_profile_returns_not_found()
    {
        var result = await _service.SetAccessAsync(1, active: false);
        Assert.True(result.Success);
        Assert.False((await _service.GetProfileAsync(1)).Data!.IsActive);
        Assert.False((await _service.SetAccessAsync(999, active: false)).Success);
    }

    [Fact]
    public async Task Deactivating_a_patient_rotates_the_security_stamp_so_existing_sessions_expire()
    {
        var before = (await _db.Users.AsNoTracking().SingleAsync(x => x.Id == UserId)).SecurityStamp;

        Assert.True((await _service.SetAccessAsync(1, active: false)).Success);

        var after = (await _db.Users.AsNoTracking().SingleAsync(x => x.Id == UserId)).SecurityStamp;
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task Reactivating_a_patient_does_not_touch_the_security_stamp()
    {
        await _service.SetAccessAsync(1, active: false);
        var stamp = (await _db.Users.AsNoTracking().SingleAsync(x => x.Id == UserId)).SecurityStamp;

        await _service.SetAccessAsync(1, active: true);

        Assert.Equal(stamp, (await _db.Users.AsNoTracking().SingleAsync(x => x.Id == UserId)).SecurityStamp);
    }

    [Theory]
    [InlineData("Female", "Z+")]
    [InlineData("Robot", "A+")]
    public async Task UpdateProfile_rejects_values_outside_the_allowed_lists(string gender, string bloodType)
    {
        var request = new UpdatePatientProfileRequest("Patient Test", "+201001234567", null, bloodType, null, null) { Gender = gender };
        var result = await _service.UpdateProfileAsync(1, request);
        Assert.False(result.Success);
        Assert.Equal(MediCare.Services.Contracts.Common.ErrorCodes.Invalid, result.ErrorCode);
    }

    [Fact]
    public async Task UpdateProfile_rejects_future_birth_date_and_local_phone_format()
    {
        var future = new UpdatePatientProfileRequest("Patient Test", "+201001234567", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)), null, null, null);
        Assert.False((await _service.UpdateProfileAsync(1, future)).Success);

        var localPhone = new UpdatePatientProfileRequest("Patient Test", "01001234567", null, null, null, null);
        Assert.False((await _service.UpdateProfileAsync(1, localPhone)).Success);
    }

    [Fact]
    public async Task UpdateProfile_stores_canonical_gender_and_blood_type()
    {
        var request = new UpdatePatientProfileRequest("Patient Test", "+201001234567", null, "ab+", null, null) { Gender = "female" };
        Assert.True((await _service.UpdateProfileAsync(1, request)).Success);
        var profile = await _db.PatientProfiles.AsNoTracking().SingleAsync(x => x.Id == 1);
        Assert.Equal("Female", profile.Gender);
        Assert.Equal("AB+", profile.BloodType);
    }
}
