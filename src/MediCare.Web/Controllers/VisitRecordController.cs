using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public class VisitRecordController : Controller
{
    private readonly IMedicalRecordService _medicalRecords;
    private readonly IDoctorProfileService _doctorProfiles;
    private readonly IAppointmentService _appointments;

    public VisitRecordController(
        IMedicalRecordService medicalRecords,
        IDoctorProfileService doctorProfiles,
        IAppointmentService appointments)
    {
        _medicalRecords = medicalRecords;
        _doctorProfiles = doctorProfiles;
        _appointments = appointments;
    }

    [HttpGet]
    public async Task<IActionResult> Create(int appointmentId, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        var appointment = await _appointments.GetByIdAsync(appointmentId, ct);

        if (!appointment.Success ||
            appointment.Data is null ||
            appointment.Data.DoctorId != doctorId.Value)
        {
            return NotFound();
        }

        //if (appointment.Data.Status != MediCare.Data.Enums.AppointmentStatus.Confirmed)
        //    return BadRequest("Only confirmed appointments can have a visit record.");
        if (appointment.Data.Status != MediCare.Data.Enums.AppointmentStatus.Completed)
        {
            TempData["DashboardMessage"] = "Complete the appointment before adding a visit record.";
            return RedirectToAction("Index", "Schedule");
        }

        var model = new VisitRecordViewModel
        {
            AppointmentId = appointment.Data.Id,
            PatientId = appointment.Data.PatientId,
            PatientName = appointment.Data.PatientName
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        VisitRecordViewModel model,
        CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);

        if (doctorId is null)
            return Forbid();

        if (!ModelState.IsValid)
            return View(model);

        var appointment = await _appointments.GetByIdAsync(
            model.AppointmentId, ct);

        if (!appointment.Success ||
            appointment.Data is null ||
            appointment.Data.DoctorId != doctorId.Value ||
            appointment.Data.PatientId != model.PatientId)
        {
            return NotFound();
        }

        var request = new CreateMedicalRecordRequest(
            model.AppointmentId,
            model.Symptoms,
            model.Diagnosis,
            model.TreatmentNotes);

        var result = await _medicalRecords.CreateAsync(
            doctorId.Value, request, ct);

        if (!result.Success)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Message ?? "Could not save the visit record.");

            return View(model);
        }

        TempData["DashboardMessage"] = "Visit record saved successfully.";

        return RedirectToAction("Index", "MyPatients");
    }

    private async Task<int?> GetCurrentDoctorId(CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return null;

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        return profile.Success ? profile.Data?.Id : null;
    }
}