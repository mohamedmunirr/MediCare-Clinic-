using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Registration;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly IAccountService _accounts;
    private readonly ISpecializationService _specializations;
    private readonly IClinicSettingsService _clinicSettings;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public AccountController(IAccountService accounts, ISpecializationService specializations,
        IClinicSettingsService clinicSettings, IWebHostEnvironment environment, IConfiguration configuration)
    {
        _accounts = accounts;
        _specializations = specializations;
        _clinicSettings = clinicSettings;
        _environment = environment;
        _configuration = configuration;
    }

    private bool UsesFakeAccounts => FeatureFlags.UseFake(_configuration, "Account");
    private bool FakeModeAllowed => !UsesFakeAccounts || _environment.IsDevelopment();

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (!FakeModeAllowed) return NotFound();
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        SetAuthViewMode();
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!FakeModeAllowed) return NotFound();
        SetAuthViewMode();
        if (!ModelState.IsValid) return View(model);

        var result = await _accounts.SignInAsync(new SignInRequest(model.Email.Trim(), model.Password, model.RememberMe), ct);
        if (!result.Success || result.Data is null)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Unable to sign in with these details.");
            return View(model);
        }

        if (UsesFakeAccounts) SignInFakeUser(result.Data.UserId, model.RememberMe);
        var destination = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl! : result.Data.RedirectPath;
        return LocalRedirect(destination);
    }

    [HttpGet]
    public async Task<IActionResult> SignUp(string accountType = "Patient", CancellationToken ct = default)
    {
        if (!FakeModeAllowed) return NotFound();
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        SetAuthViewMode();
        ViewBag.DoctorApprovalRequired = await DoctorApprovalRequiredAsync(ct);
        await LoadSpecializations(ct);
        return View(new SignUpViewModel { AccountType = accountType == "Doctor" ? "Doctor" : "Patient" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignUp(SignUpViewModel model, CancellationToken ct)
    {
        if (!FakeModeAllowed) return NotFound();
        SetAuthViewMode();
        ViewBag.DoctorApprovalRequired = await DoctorApprovalRequiredAsync(ct);
        model.FullName = (model.FullName ?? string.Empty).Trim();
        model.Email = (model.Email ?? string.Empty).Trim();
        model.Phone = (model.Phone ?? string.Empty).Trim();

        if (!string.IsNullOrWhiteSpace(model.Phone) && !PhoneNumberNormalizer.TryNormalize(model.Phone, out _))
            ModelState.AddModelError(nameof(model.Phone), "Use international format, for example +201001234567.");

        if (model.AccountType is not ("Patient" or "Doctor"))
            ModelState.AddModelError(nameof(model.AccountType), "Choose Patient or Doctor.");

        if (model.AccountType == "Doctor")
        {
            if (model.SpecializationId is null or <= 0) ModelState.AddModelError(nameof(model.SpecializationId), "Choose your specialization.");
            if (string.IsNullOrWhiteSpace(model.City)) ModelState.AddModelError(nameof(model.City), "City is required for doctor registration.");
            if (model.Fee is null or <= 0) ModelState.AddModelError(nameof(model.Fee), "Enter a consultation fee greater than zero.");
            if (string.IsNullOrWhiteSpace(model.LicenseNumber)) ModelState.AddModelError(nameof(model.LicenseNumber), "Medical license number is required.");
        }

        if (!ModelState.IsValid)
        {
            await LoadSpecializations(ct);
            return View(model);
        }

        ServiceResult<string> result;
        if (model.AccountType == "Doctor")
        {
            result = await _accounts.RegisterDoctorAsync(new RegisterDoctorRequest(
                model.FullName, model.Email, model.Phone, model.Password, model.SpecializationId!.Value,
                model.City!.Trim(), model.Fee!.Value, model.LicenseNumber!.Trim()), ct);
        }
        else
        {
            var patientRequest = new RegisterPatientRequest(model.FullName, model.Email, model.Phone, model.Password,
                model.DateOfBirth, model.BloodType, model.Allergies) { Gender = model.Gender };
            result = await _accounts.RegisterPatientAsync(patientRequest, ct);
        }

        if (!result.Success || string.IsNullOrWhiteSpace(result.Data))
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Registration could not be completed.");
            await LoadSpecializations(ct);
            return View(model);
        }

        if (model.AccountType == "Doctor")
        {
            Response.Cookies.Delete(DevRole.UserCookieName);
            Response.Cookies.Delete(DevRole.CookieName);

            if (!await DoctorApprovalRequiredAsync(ct))
            {
                if (UsesFakeAccounts)
                {
                    SignInFakeUser(result.Data, rememberMe: true);
                }
                else
                {
                    var signIn = await _accounts.SignInAsync(new SignInRequest(model.Email, model.Password, RememberMe: true), ct);
                    if (!signIn.Success)
                    {
                        TempData.Error(signIn.Message ?? "Your doctor account was created and approved. Please sign in.");
                        return RedirectToAction(nameof(Login));
                    }
                }
                TempData.Success("Your doctor account is approved. Welcome to your dashboard.");
                return Redirect("/Dashboard/Doctor");
            }

            return View("Pending", new PendingRegistrationViewModel(model.FullName, model.Email));
        }

        if (UsesFakeAccounts)
        {
            SignInFakeUser(result.Data, rememberMe: true);
        }
        else
        {
            var signIn = await _accounts.SignInAsync(new SignInRequest(model.Email, model.Password, RememberMe: true), ct);
            if (!signIn.Success)
            {
                TempData.Error(signIn.Message ?? "Your account was created. Please sign in.");
                return RedirectToAction(nameof(Login));
            }
        }
        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await _accounts.SignOutAsync(ct);
        Response.Cookies.Delete(DevRole.UserCookieName);
        Response.Cookies.Delete(DevRole.CookieName);
        return RedirectToAction("Index", "Home");
    }

    private void SetAuthViewMode()
    {
        ViewBag.UsesFakeAccounts = UsesFakeAccounts;
        ViewBag.DemoPassword = MediCare.Data.Seed.DbSeeder.DemoPassword;
    }

    // Same safe default as the account service: if settings cannot be read, new doctors stay pending.
    private async Task<bool> DoctorApprovalRequiredAsync(CancellationToken ct)
    {
        try { return (await _clinicSettings.GetAsync(ct)).ApproveDoctorsManually; }
        catch (Exception ex) when (ex is not OperationCanceledException) { return true; }
    }

    private void SignInFakeUser(string userId, bool rememberMe)
    {
        Response.Cookies.Delete(DevRole.CookieName);
        Response.Cookies.Append(DevRole.UserCookieName, userId, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Secure = Request.IsHttps,
            Expires = rememberMe ? DateTimeOffset.UtcNow.AddDays(14) : DateTimeOffset.UtcNow.AddHours(8)
        });
    }

    private async Task LoadSpecializations(CancellationToken ct) =>
        ViewBag.Specializations = await _specializations.ListAsync(ct);
}
