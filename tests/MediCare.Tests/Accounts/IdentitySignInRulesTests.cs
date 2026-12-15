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

namespace MediCare.Tests.Accounts;

// Owner: Malak. The login rules from the plan: a Pending, Rejected or Suspended doctor and a suspended patient must not get in.
// Only the "refused" paths are tested here (they return before the cookie is written, so no HttpContext is needed).
public class IdentitySignInRulesTests : IAsyncLifetime
{
    private const string Password = "Test@12345a";   // test data only

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ServiceProvider _provider = null!;
    private ApplicationDbContext _db = null!;
    private UserManager<ApplicationUser> _users = null!;
    private FakeStore _store = null!;
    private IdentityAccountService _service = null!;
    private int _nextId = 9000;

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
            options.User.RequireUniqueEmail = true;
        }).AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();
        services.AddSingleton<FakeStore>();
        services.AddScoped<IDoctorProfileService, FakeDoctorProfileService>();
        services.AddScoped<IdentityAccountService>();
        _provider = services.BuildServiceProvider();
        _db = _provider.GetRequiredService<ApplicationDbContext>();
        await _db.Database.EnsureCreatedAsync();
        foreach (var role in new[] { Roles.Patient, Roles.Doctor, Roles.Admin })
            _db.Roles.Add(new IdentityRole { Id = "role-" + role, Name = role, NormalizedName = role.ToUpperInvariant() });
        await _db.SaveChangesAsync();
        _users = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        _store = _provider.GetRequiredService<FakeStore>();
        _service = _provider.GetRequiredService<IdentityAccountService>();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<ApplicationUser> CreateUserAsync(string email, string role)
    {
        var user = new ApplicationUser { UserName = email, Email = email, FullName = email, EmailConfirmed = true };
        var created = await _users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        await _users.AddToRoleAsync(user, role);
        return user;
    }

    private async Task<ApplicationUser> CreateDoctorAsync(string email, DoctorStatus status)
    {
        var user = await CreateUserAsync(email, Roles.Doctor);
        _store.Doctors.Add(new DoctorProfileDto(_nextId++, user.Id, "Dr. " + email, 1, "Cardiology", "Cairo", null, null, 300m, 30, status, null));
        return user;
    }

    private async Task<ApplicationUser> CreatePatientAsync(string email, bool active)
    {
        var user = await CreateUserAsync(email, Roles.Patient);
        _db.PatientProfiles.Add(new PatientProfile { UserId = user.Id, IsActive = active });
        await _db.SaveChangesAsync();
        return user;
    }

    [Theory]
    [InlineData(DoctorStatus.Pending, "pending")]
    [InlineData(DoctorStatus.Rejected, "rejected")]
    [InlineData(DoctorStatus.Suspended, "suspended")]
    public async Task Doctor_that_is_not_approved_cannot_sign_in(DoctorStatus status, string wordInMessage)
    {
        await CreateDoctorAsync("doctor@example.test", status);

        var result = await _service.SignInAsync(new SignInRequest("doctor@example.test", Password));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotAllowed, result.ErrorCode);
        Assert.Contains(wordInMessage, result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Doctor_without_a_profile_cannot_sign_in()
    {
        await CreateUserAsync("noprofile@example.test", Roles.Doctor);

        var result = await _service.SignInAsync(new SignInRequest("noprofile@example.test", Password));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotAllowed, result.ErrorCode);
    }

    [Fact]
    public async Task Suspended_patient_cannot_sign_in()
    {
        await CreatePatientAsync("suspended@example.test", active: false);

        var result = await _service.SignInAsync(new SignInRequest("suspended@example.test", Password));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotAllowed, result.ErrorCode);
        Assert.Contains("inactive", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Patient_without_a_profile_cannot_sign_in()
    {
        await CreateUserAsync("orphan@example.test", Roles.Patient);

        var result = await _service.SignInAsync(new SignInRequest("orphan@example.test", Password));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotAllowed, result.ErrorCode);
    }

    [Fact]
    public async Task User_without_an_application_role_cannot_sign_in()
    {
        var user = new ApplicationUser { UserName = "norole@example.test", Email = "norole@example.test", FullName = "No Role", EmailConfirmed = true };
        Assert.True((await _users.CreateAsync(user, Password)).Succeeded);

        var result = await _service.SignInAsync(new SignInRequest("norole@example.test", Password));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotAllowed, result.ErrorCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_give_the_same_message()
    {
        await CreatePatientAsync("real@example.test", active: true);

        var wrongPassword = await _service.SignInAsync(new SignInRequest("real@example.test", "Wrong@12345x"));
        var unknownEmail = await _service.SignInAsync(new SignInRequest("nobody@example.test", Password));

        Assert.False(wrongPassword.Success);
        Assert.False(unknownEmail.Success);
        Assert.Equal(unknownEmail.Message, wrongPassword.Message);
    }

    [Fact]
    public async Task Account_is_locked_after_repeated_wrong_passwords()
    {
        await CreatePatientAsync("lock@example.test", active: true);

        ServiceResult<SignInResultDto>? last = null;
        for (var i = 0; i < 6; i++)
            last = await _service.SignInAsync(new SignInRequest("lock@example.test", "Wrong@12345x"));

        Assert.NotNull(last);
        Assert.False(last!.Success);
        Assert.Contains("locked", last.Message, StringComparison.OrdinalIgnoreCase);
    }
}
