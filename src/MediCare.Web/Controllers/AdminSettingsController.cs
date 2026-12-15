using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf. Specializations and clinic settings (prototype: Admin > Settings).
[Authorize(Roles = Roles.Admin)]
[Route("Admin/Settings")]
public class AdminSettingsController : Controller
{
    private readonly ISpecializationService _specs;
    private readonly IClinicSettingsService _settings;
    private readonly IImageStorage _imageStorage;
    private readonly ILogger<AdminSettingsController> _log;

    public AdminSettingsController(
        ISpecializationService specs,
        IClinicSettingsService settings,
        IImageStorage imageStorage,
        ILogger<AdminSettingsController> log)
    {
        _specs = specs;
        _settings = settings;
        _imageStorage = imageStorage;
        _log = log;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var form = TempData.Peek("Settings.Form") is string json
            ? System.Text.Json.JsonSerializer.Deserialize<ClinicSettingsForm>(json)! // keep what the admin typed after a failed save
            : ClinicSettingsForm.From(await _settings.GetAsync(ct));
        TempData.Remove("Settings.Form");
        return View(new AdminSettingsViewModel(await _specs.ListAsync(ct), form));
    }

    [HttpPost("specializations")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddSpecialization(string? name, CancellationToken ct)
    {
        var result = await _specs.AddAsync(name ?? "", ct);
        if (result.Success)
        {
            _log.LogInformation("Admin {AdminUserId} {AdminAction} specialization {SpecializationId}", User.GetUserId(), "Add", result.Data);
            TempData.Success("Specialization added");
        }
        else TempData.Error(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("specializations/{id:int}/remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveSpecialization(int id, CancellationToken ct)
    {
        var result = await _specs.RemoveAsync(id, ct);
        if (result.Success)
        {
            _log.LogInformation("Admin {AdminUserId} {AdminAction} specialization {SpecializationId}", User.GetUserId(), "Remove", id);
            TempData.Success("Specialization removed");
        }
        else TempData.Error(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(ClinicSettingsForm form, CancellationToken ct)
    {
        // Stored image paths always come from the database, never from the posted form.
        var current = await _settings.GetAsync(ct);
        form.HeroImageUrl = current.HeroImageUrl;
        form.SecondaryImageUrl = current.SecondaryImageUrl;

        var uploaded = new List<string>();   // new files, removed again if anything below fails
        var replaced = new List<string?>();  // old files, removed only after the settings were saved

        async Task<bool> TryUploadAsync(IFormFile? file, Action<string> assign, string? old, string label)
        {
            if (file is not { Length: > 0 }) return true;
            var upload = await _imageStorage.SaveImageAsync(file, "home", ct);
            if (!upload.Success)
            {
                TempData.Error($"{label}: {upload.Error ?? "invalid image."}");
                return false;
            }
            uploaded.Add(upload.Url!);
            replaced.Add(old);
            assign(upload.Url!);
            return true;
        }

        var ok = await TryUploadAsync(form.HeroImageFile, u => form.HeroImageUrl = u, current.HeroImageUrl, "Hero image")
              && await TryUploadAsync(form.SecondaryImageFile, u => form.SecondaryImageUrl = u, current.SecondaryImageUrl, "Secondary image");

        if (ok)
        {
            var result = await _settings.SaveAsync(form.ToDto(), ct);
            if (result.Success)
            {
                foreach (var old in replaced) _imageStorage.DeleteIfLocalUpload(old);
                _log.LogInformation("Admin {AdminUserId} {AdminAction} clinic settings", User.GetUserId(), "Save");
                TempData.Success(uploaded.Count > 0 ? "Settings and home page images saved" : "Settings saved");
                return RedirectToAction(nameof(Index));
            }
            TempData.Error(result);
        }

        // Failed: drop the files we just stored, keep what the admin typed (files cannot be kept by the browser).
        foreach (var url in uploaded) _imageStorage.DeleteIfLocalUpload(url);
        form.HeroImageUrl = current.HeroImageUrl;
        form.SecondaryImageUrl = current.SecondaryImageUrl;
        TempData["Settings.Form"] = System.Text.Json.JsonSerializer.Serialize(form);
        return RedirectToAction(nameof(Index));
    }
}
