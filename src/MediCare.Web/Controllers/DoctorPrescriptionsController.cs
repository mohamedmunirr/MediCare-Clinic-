using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Leqaa. Doctor prescription creation and details.
[Authorize(Roles = Roles.Doctor)]
public class DoctorPrescriptionsController : Controller
{
    private readonly IPrescriptionService _prescriptions;
    private readonly IMedicalRecordService _medicalRecords;
    private readonly IDoctorProfileService _doctorProfiles;

    public DoctorPrescriptionsController(
        IPrescriptionService prescriptions,
        IMedicalRecordService medicalRecords,
        IDoctorProfileService doctorProfiles)
    {
        _prescriptions = prescriptions;
        _medicalRecords = medicalRecords;
        _doctorProfiles = doctorProfiles;
    }

    [HttpGet]
    public async Task<IActionResult> Create(
        int medicalRecordId,
        int patientId,
        CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        var records = await _medicalRecords.GetForDoctorAsync(
            doctorId.Value,
            patientId,
            ct);

        if (!records.Success ||
            records.Data is null ||
            !records.Data.Any(r => r.Id == medicalRecordId))
        {
            return NotFound("Medical record was not found.");
        }

        var model = new CreatePrescriptionViewModel
        {
            MedicalRecordId = medicalRecordId
        };

        ViewBag.PatientId = patientId;

        return View("~/Views/Prescriptions/Create.cshtml", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        int patientId,
        CreatePrescriptionViewModel model,
        CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        var records = await _medicalRecords.GetForDoctorAsync(
            doctorId.Value,
            patientId,
            ct);

        if (!records.Success ||
            records.Data is null ||
            !records.Data.Any(r => r.Id == model.MedicalRecordId))
        {
            return NotFound("Medical record was not found.");
        }

        if (model.Items is null || model.Items.Count == 0)
        {
            ModelState.AddModelError(
                nameof(model.Items),
                "Add at least one prescription item.");
        }

        if (!ModelState.IsValid)
        {
            ViewBag.PatientId = patientId;
            return View("~/Views/Prescriptions/Create.cshtml", model);
        }

        var items = (model.Items ?? new List<PrescriptionItemInputModel>())
            .Select(item => new PrescriptionItemDto(
                item.Medication,
                item.Dosage,
                item.Frequency,
                item.DurationDays))
            .ToList();

        var request = new CreatePrescriptionRequest(
            model.MedicalRecordId,
            model.Notes,
            model.ValidDays,
            items);

        var result = await _prescriptions.CreateAsync(
            doctorId.Value,
            request,
            ct);

        if (!result.Success || result.Data is null)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Message ?? "Could not create prescription.");

            ViewBag.PatientId = patientId;
            return View("~/Views/Prescriptions/Create.cshtml", model);
        }

        TempData["DashboardMessage"] =
            "Prescription created successfully.";

        return RedirectToAction(
            nameof(Details),
            new
            {
                id = result.Data.Id,
                patientId
            });
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        int patientId,
        CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        var records = await _medicalRecords.GetForDoctorAsync(
            doctorId.Value,
            patientId,
            ct);

        if (!records.Success || records.Data is null)
            return NotFound();

        var result = await _prescriptions.GetPrintDataAsync(
            id,
            ct);

        if (!result.Success || result.Data is null)
            return NotFound("Prescription was not found.");

        var ownsRecord = records.Data.Any(
            record => record.Id == result.Data.MedicalRecordId);

        if (!ownsRecord)
            return NotFound();

        return View("~/Views/Prescriptions/Details.cshtml", result.Data);
    }

    private async Task<int?> GetCurrentDoctorId(CancellationToken ct)
    {
        var userId = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(userId))
            return null;

        var profile = await _doctorProfiles.GetByUserIdAsync(
            userId,
            ct);

        if (!profile.Success || profile.Data is null)
            return null;

        return profile.Data.Id;
    }
}
