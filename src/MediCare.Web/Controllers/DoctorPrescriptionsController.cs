using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediCare.Services.Contracts.Booking;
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
    private readonly IAppointmentService _appointments;

    public DoctorPrescriptionsController(
        IPrescriptionService prescriptions,
        IMedicalRecordService medicalRecords,
        IDoctorProfileService doctorProfiles,
        IAppointmentService appointments)
    {
        _prescriptions = prescriptions;
        _medicalRecords = medicalRecords;
        _doctorProfiles = doctorProfiles;
        _appointments = appointments;
    }

    [HttpGet]
    public async Task<IActionResult> Create(
        int? medicalRecordId,
        int patientId,
        CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        if (patientId <= 0)
            return NotFound("Patient was not found.");

        var patientName = await FindPatientNameAsync(doctorId.Value, patientId, ct);
        var model = new CreatePrescriptionViewModel();

        if (medicalRecordId is int recordId && recordId > 0)
        {
            var records = await _medicalRecords.GetForDoctorAsync(
                doctorId.Value,
                patientId,
                ct);

            var record = records.Success && records.Data is not null
                ? records.Data.FirstOrDefault(r => r.Id == recordId)
                : null;

            if (record is null)
                return NotFound("Medical record was not found.");

            model.MedicalRecordId = record.Id;
            model.Diagnosis = record.Diagnosis;
        }
        else if (patientName is null)
        {
            // Standalone prescription: no visit record, but the doctor must know this patient.
            return Forbid();
        }

        if (patientName is null)
            return NotFound("Patient was not found.");

        ViewBag.PatientId = patientId;
        ViewBag.PatientName = patientName;
        ViewBag.Diagnosis = model.Diagnosis;

        return View("~/Views/Prescriptions/Create.cshtml", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        int patientId,
        CreatePrescriptionViewModel model,
        CancellationToken ct)
    {
        var isAjax = string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        if (patientId <= 0)
            return NotFound("Patient was not found.");

        var recordId = model.MedicalRecordId is int rid && rid > 0 ? rid : (int?)null;
        var patientName = await FindPatientNameAsync(doctorId.Value, patientId, ct);
        string? recordDiagnosis = null;

        if (recordId is int linkedRecordId)
        {
            var records = await _medicalRecords.GetForDoctorAsync(
                doctorId.Value,
                patientId,
                ct);

            var record = records.Success && records.Data is not null
                ? records.Data.FirstOrDefault(r => r.Id == linkedRecordId)
                : null;

            if (record is null)
                return NotFound("Medical record was not found.");

            recordDiagnosis = record.Diagnosis;
            model.Diagnosis = record.Diagnosis;
        }
        else if (patientName is null)
        {
            return Forbid();
        }

        if (model.Items is null || model.Items.Count == 0)
        {
            ModelState.AddModelError(
                nameof(model.Items),
                "Add at least one prescription item.");
        }

        if (!ModelState.IsValid)
        {
            if (isAjax) return PrescriptionError("Please check the prescription fields.");
            return RenderCreate(model, patientId, patientName, recordDiagnosis);
        }

        var items = model.Items!
            .Select(item => new PrescriptionItemDto(
                item.Medication,
                item.Dosage,
                item.Frequency,
                item.DurationDays))
            .ToList();

        var request = new CreatePrescriptionRequest(
            recordId,
            model.Notes,
            model.ValidDays,
            items,
            patientId,
            recordId is null ? model.Diagnosis : recordDiagnosis);

        var result = await _prescriptions.CreateAsync(
            doctorId.Value,
            request,
            ct);

        if (!result.Success || result.Data is null)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Message ?? "Could not create prescription.");

            if (isAjax) return PrescriptionError("Could not create prescription.");
            return RenderCreate(model, patientId, patientName, recordDiagnosis);
        }

        if (isAjax)
        {
            return Ok(new
            {
                success = true,
                id = result.Data.Id,
                number = result.Data.Number,
                message = $"Prescription {result.Data.Number} created successfully.",
                detailsUrl = Url.Action(nameof(Details), "DoctorPrescriptions", new
                {
                    id = result.Data.Id,
                    patientId
                })
            });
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

        var result = await _prescriptions.GetPrintDataAsync(
            id,
            ct);

        if (!result.Success || result.Data is null)
            return NotFound("Prescription was not found.");

        var prescription = result.Data;
        bool ownsPrescription;

        if (prescription.DoctorId is int prescriptionDoctorId)
        {
            ownsPrescription = prescriptionDoctorId == doctorId.Value &&
                (prescription.PatientId is null || prescription.PatientId == patientId);
        }
        else
        {
            // Legacy/stub prescriptions without direct ownership fall back to the visit record.
            var records = await _medicalRecords.GetForDoctorAsync(
                doctorId.Value,
                patientId,
                ct);

            ownsPrescription = records.Success &&
                records.Data is not null &&
                prescription.MedicalRecordId is int recordId &&
                records.Data.Any(record => record.Id == recordId);
        }

        if (!ownsPrescription)
            return NotFound("Prescription was not found.");

        return View("~/Views/Prescriptions/Details.cshtml", prescription);
    }

    private IActionResult PrescriptionError(string fallbackMessage)
    {
        var errors = ModelState.Values
            .SelectMany(entry => entry.Errors)
            .Select(error => error.ErrorMessage)
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Distinct()
            .ToList();

        if (errors.Count == 0)
            errors.Add(fallbackMessage);

        return BadRequest(new
        {
            success = false,
            message = errors[0],
            errors
        });
    }

    private IActionResult RenderCreate(
        CreatePrescriptionViewModel model,
        int patientId,
        string? patientName,
        string? recordDiagnosis)
    {
        ViewBag.PatientId = patientId;
        ViewBag.PatientName = patientName;
        ViewBag.Diagnosis = recordDiagnosis ?? model.Diagnosis;
        return View("~/Views/Prescriptions/Create.cshtml", model);
    }

    private async Task<string?> FindPatientNameAsync(
        int doctorId,
        int patientId,
        CancellationToken ct)
    {
        var appointments = await _appointments.GetForDoctorAsync(doctorId, ct: ct);
        return appointments.FirstOrDefault(a => a.PatientId == patientId)?.PatientName;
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
