using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize(Roles = Roles.Patient)]
public sealed class PatientProfileController : Controller
{
    private readonly IPatientService _patients;
    private readonly INotificationService _notifications;

    public PatientProfileController(IPatientService patients, INotificationService notifications)
    {
        _patients = patients;
        _notifications = notifications;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Forbid();
        var result = await _patients.GetByUserIdAsync(userId, ct);
        if (!result.Success || result.Data is null) return NotFound("Patient profile was not found.");
        var model = PatientProfileEditViewModel.From(result.Data);
        await LoadPreferencesAsync(model, userId, ct);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(PatientProfileEditViewModel model, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Forbid();
        if (!string.IsNullOrWhiteSpace(model.Phone) && !PhoneNumberNormalizer.TryNormalize(model.Phone, out _))
            ModelState.AddModelError(nameof(model.Phone), "Use international format, for example +201001234567.");
        if (!ModelState.IsValid)
        {
            await LoadPreferencesAsync(model, userId, ct);
            return View("Index", model);
        }

        var current = await _patients.GetByUserIdAsync(userId, ct);
        if (!current.Success || current.Data is null) return NotFound("Patient profile was not found.");
        if (current.Data.Id != model.Id) return Forbid();

        var updateRequest = new UpdatePatientProfileRequest(model.FullName, model.Phone, model.DateOfBirth,
            model.BloodType, model.Allergies, model.MedicalHistory) { Gender = model.Gender };
        var result = await _patients.UpdateProfileAsync(model.Id, updateRequest, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Profile could not be updated.");
            await LoadPreferencesAsync(model, userId, ct);
            return View("Index", model);
        }

        TempData.Success("Your profile was updated successfully.");
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadPreferencesAsync(PatientProfileEditViewModel model, string userId, CancellationToken ct)
    {
        var preferences = await _notifications.GetPreferencesAsync(userId, ct);
        model.Notifications = NotificationPreferencesEditViewModel.From(preferences);
        model.Notifications.ReturnUrl = Url.Action(nameof(Index), "PatientProfile");
    }
}
