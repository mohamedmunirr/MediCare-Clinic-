using System.Net;
using System.Text.RegularExpressions;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// End-to-end checks for Admin Settings taking effect in the shared layout, sign-up page and doctor registration.
public class AdminSettingsUiTests
{
    private static string AntiforgeryToken(string html)
    {
        var tag = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(tag.Success, "Antiforgery token input was not found in the page.");
        var value = Regex.Match(tag.Value, "value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.True(value.Success, "Antiforgery token value was not found.");
        return value.Groups[1].Value;
    }

    private static FormUrlEncodedContent DoctorSignUpForm(string token, string email, string license) =>
        new(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["AccountType"] = "Doctor",
            ["FullName"] = "Dr UI Signup",
            ["Email"] = email,
            ["Phone"] = "+201001234567",
            ["Password"] = "StrongPass1!",
            ["ConfirmPassword"] = "StrongPass1!",
            ["SpecializationId"] = "1",
            ["City"] = "Cairo",
            ["Fee"] = "400",
            ["LicenseNumber"] = license,
        });

    [Fact]
    public async Task Configured_clinic_name_is_used_in_page_title_and_header()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        lock (store.Lock) store.Settings = store.Settings with { ClinicName = "MediCare Giza" };
        using var client = factory.CreateHttpsClient();

        var html = await (await client.AsAnonymous().GetAsync("/")).Content.ReadAsStringAsync();

        Assert.Contains("MediCare Giza</title>", html);
        Assert.Contains("class=\"logo\" href=\"/\">MediCare Giza</a>", html);
    }

    [Fact]
    public async Task Disabling_dark_mode_forces_light_theme_and_hides_the_toggle()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        lock (store.Lock) store.Settings = store.Settings with { AllowDarkMode = false };
        using var client = factory.CreateHttpsClient();

        var html = await (await client.AsAnonymous().GetAsync("/")).Content.ReadAsStringAsync();

        Assert.Contains("<html lang=\"en\" data-theme=\"light\">", html);
        Assert.Contains("name=\"color-scheme\" content=\"light\"", html);
        Assert.DoesNotContain("data-ui-theme-toggle", html);
        Assert.DoesNotContain("mc.theme", html);
    }

    [Theory]
    [InlineData(true, "<strong>Pending</strong>", "approved automatically")]
    [InlineData(false, "approved automatically", "<strong>Pending</strong>")]
    public async Task Sign_up_notice_reflects_the_doctor_approval_setting(bool approveManually, string expected, string absent)
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        lock (store.Lock) store.Settings = store.Settings with { ApproveDoctorsManually = approveManually };
        using var client = factory.CreateHttpsClient();

        var html = await (await client.AsAnonymous().GetAsync("/Account/SignUp")).Content.ReadAsStringAsync();

        Assert.Contains(expected, html);
        Assert.DoesNotContain(absent, html);
    }

    [Fact]
    public async Task Auto_approved_doctor_signup_signs_in_and_redirects_to_doctor_dashboard()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        lock (store.Lock) store.Settings = store.Settings with { ApproveDoctorsManually = false, DefaultSlotMinutes = 20 };
        using var client = factory.CreateHttpsClient(allowAutoRedirect: false);

        var formPage = await client.AsAnonymous().GetAsync("/Account/SignUp");
        var token = AntiforgeryToken(await formPage.Content.ReadAsStringAsync());

        var response = await client.PostAsync("/Account/SignUp", DoctorSignUpForm(token, "auto.ui@example.test", "LIC-UI-AUTO"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Dashboard/Doctor", response.Headers.Location!.ToString());
        FakeAccountRecord account;
        lock (store.Lock) account = store.Accounts.Single(a => a.Email == "auto.ui@example.test");
        var doctor = store.Doctors.Single(d => d.UserId == account.UserId);
        Assert.Equal(DoctorStatus.Approved, doctor.Status);
        Assert.Equal(20, doctor.SlotMinutes);
        Assert.Equal("LIC-UI-AUTO", account.LicenseNumber);
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies, c => c.StartsWith($"dev_user={account.UserId}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Manual_doctor_signup_stays_pending_without_signing_in()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        lock (store.Lock) store.Settings = store.Settings with { ApproveDoctorsManually = true, DefaultSlotMinutes = 15 };
        using var client = factory.CreateHttpsClient(allowAutoRedirect: false);

        var formPage = await client.AsAnonymous().GetAsync("/Account/SignUp");
        var token = AntiforgeryToken(await formPage.Content.ReadAsStringAsync());

        var response = await client.PostAsync("/Account/SignUp", DoctorSignUpForm(token, "manual.ui@example.test", "LIC-UI-MANUAL"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Your doctor account is pending approval", html);
        Assert.Contains("Pending", html);
        FakeAccountRecord account;
        lock (store.Lock) account = store.Accounts.Single(a => a.Email == "manual.ui@example.test");
        var doctor = store.Doctors.Single(d => d.UserId == account.UserId);
        Assert.Equal(DoctorStatus.Pending, doctor.Status);
        Assert.Equal(15, doctor.SlotMinutes);

        using var scope = factory.Services.CreateScope();
        var signIn = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .SignInAsync(new SignInRequest("manual.ui@example.test", "StrongPass1!"));
        Assert.False(signIn.Success);
        Assert.Equal(ErrorCodes.NotAllowed, signIn.ErrorCode);
    }
}
