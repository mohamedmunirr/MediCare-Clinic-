using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace MediCare.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public class MedicalDocumentsController : Controller
{
    private readonly IMedicalRecordService _medicalRecords;
    private readonly IDoctorProfileService _doctorProfiles;

    public MedicalDocumentsController(
        IMedicalRecordService medicalRecords,
        IDoctorProfileService doctorProfiles)
    {
        _medicalRecords = medicalRecords;
        _doctorProfiles = doctorProfiles;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(
        int recordId,
        IFormFile? file,
        CancellationToken ct)
    {
        var userId = User.FindFirst(
            ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profile = await _doctorProfiles.GetByUserIdAsync(
            userId, ct);

        if (!profile.Success || profile.Data is null)
            return Forbid();

        if (file is null || file.Length == 0)
        {
            TempData["DashboardMessage"] =
                "Please select a file.";

            return RedirectToAction("Index", "MyPatients");
        }

        using var stream = file.OpenReadStream();

        var result = await _medicalRecords.AddDocumentAsync(
            profile.Data.Id,
            recordId,
            file.FileName,
            file.ContentType,
            stream,
            ct);

        TempData["DashboardMessage"] = result.Success
            ? "Document uploaded successfully."
            : result.Message ?? "Could not upload document.";

        return RedirectToAction("Index", "MyPatients");
    }
}