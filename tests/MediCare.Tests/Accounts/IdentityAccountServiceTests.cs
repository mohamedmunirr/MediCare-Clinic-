using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MediCare.Tests.Accounts;

public class IdentityAccountServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ServiceProvider _provider = null!;
    private ApplicationDbContext _db = null!;
    private IdentityAccountService _service = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(_connection));
        services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.User.RequireUniqueEmail = true;
        }).AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();
        services.AddSingleton<FakeStore>();
        services.AddScoped<IDoctorProfileService, FakeDoctorProfileService>();
        services.AddScoped<IdentityAccountService>();
        _provider = services.BuildServiceProvider();
        _db = _provider.GetRequiredService<ApplicationDbContext>();
        await _db.Database.EnsureCreatedAsync();
        _db.Roles.Add(new IdentityRole { Id = "role-patient", Name = Roles.Patient, NormalizedName = Roles.Patient.ToUpperInvariant() });
        _db.Roles.Add(new IdentityRole { Id = "role-doctor", Name = Roles.Doctor, NormalizedName = Roles.Doctor.ToUpperInvariant() });
        _db.Roles.Add(new IdentityRole { Id = "role-admin", Name = Roles.Admin, NormalizedName = Roles.Admin.ToUpperInvariant() });
        await _db.SaveChangesAsync();
        _service = _provider.GetRequiredService<IdentityAccountService>();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task RegisterPatient_creates_identity_user_role_profile_gender_and_default_preferences()
    {
        var request = new RegisterPatientRequest("Test Patient", "patient@identity.test", "+20 (100) 123-4567", "StrongPass1!",
            new DateOnly(1998, 3, 4), "A+", "Penicillin") { Gender = "Female" };
        var result = await _service.RegisterPatientAsync(request);

        Assert.True(result.Success, result.Message);
        var user = await _db.Users.SingleAsync(x => x.Id == result.Data);
        Assert.Equal("patient@identity.test", user.Email);
        Assert.Equal("+201001234567", user.PhoneNumber);
        Assert.True(await _db.UserRoles.AnyAsync(x => x.UserId == user.Id && x.RoleId == "role-patient"));
        var profile = await _db.PatientProfiles.SingleAsync(x => x.UserId == user.Id);
        Assert.Equal("Female", profile.Gender);
        Assert.Equal("Penicillin", profile.Allergies);
        var preferences = await _db.NotificationPreferences.SingleAsync(x => x.UserId == user.Id);
        Assert.True(preferences.InAppEnabled && preferences.EmailEnabled && preferences.SmsEnabled && preferences.ReminderEnabled);
    }

    [Fact]
    public async Task RegisterPatient_rejects_invalid_international_phone_without_creating_user()
    {
        var result = await _service.RegisterPatientAsync(new RegisterPatientRequest(
            "Test Patient", "bad-phone@identity.test", "01001234567", "StrongPass1!"));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.Invalid, result.ErrorCode);
        Assert.Empty(await _db.Users.ToListAsync());
        Assert.Empty(await _db.PatientProfiles.ToListAsync());
    }

    [Fact]
    public async Task RegisterPatient_rejects_duplicate_email()
    {
        var request = new RegisterPatientRequest("Test Patient", "duplicate@identity.test", "+201001234567", "StrongPass1!");
        Assert.True((await _service.RegisterPatientAsync(request)).Success);

        var duplicate = await _service.RegisterPatientAsync(request);
        Assert.False(duplicate.Success);
        Assert.Equal(1, await _db.Users.CountAsync());
    }

    [Fact]
    public async Task RegisterPatient_rejects_unknown_blood_type_and_future_birth_date()
    {
        var badBlood = await _service.RegisterPatientAsync(new RegisterPatientRequest(
            "Test Patient", "blood@identity.test", "+201001234567", "StrongPass1!", null, "Q+", null));
        Assert.False(badBlood.Success);

        var future = await _service.RegisterPatientAsync(new RegisterPatientRequest(
            "Test Patient", "future@identity.test", "+201001234567", "StrongPass1!", DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1))));
        Assert.False(future.Success);
        Assert.Empty(await _db.Users.ToListAsync());
    }

    [Fact]
    public async Task RegisterDoctor_requires_license_specialization_city_and_positive_fee()
    {
        var result = await _service.RegisterDoctorAsync(new RegisterDoctorRequest(
            "Dr Test", "doc@identity.test", "+201001234567", "StrongPass1!", 0, "", 0m, null));
        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.Invalid, result.ErrorCode);
        Assert.Empty(await _db.Users.ToListAsync());
    }

    [Fact]
    public async Task RegisterPatient_rejects_weak_password_from_identity_policy()
    {
        var result = await _service.RegisterPatientAsync(new RegisterPatientRequest(
            "Test Patient", "weak@identity.test", "+201001234567", "alllowercase"));
        Assert.False(result.Success);
        Assert.Empty(await _db.Users.ToListAsync());
    }
}
