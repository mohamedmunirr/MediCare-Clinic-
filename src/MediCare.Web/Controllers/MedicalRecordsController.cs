using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public class MedicalRecordsController : Controller
{
    private readonly IMedicalRecordService _medicalRecords;
    private readonly IDoctorProfileService _doctorProfiles;
    private readonly IAppointmentService _appointments;
    private readonly IPatientService _patients;

    public MedicalRecordsController(
        IMedicalRecordService medicalRecords,
        IDoctorProfileService doctorProfiles,
        IAppointmentService appointments,
        IPatientService patients)
    {
        _medicalRecords = medicalRecords;
        _doctorProfiles = doctorProfiles;
        _appointments = appointments;
        _patients = patients;
    }

    public async Task<IActionResult> Index(int patientId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);
        if (!profile.Success || profile.Data is null)
            return NotFound("Doctor profile was not found.");

        var doctorId = profile.Data.Id;

        var hasRelationship = await _appointments.HasRelationshipAsync(doctorId, patientId, ct);
        if (!hasRelationship)
            return Forbid();

        var result = await _medicalRecords.GetForDoctorAsync(doctorId, patientId, ct);
        if (!result.Success || result.Data is null)
            return NotFound("Medical records were not found.");

        var patientProfileResult = await _patients.GetProfileAsync(patientId, ct);
        var patientProfile = patientProfileResult.Success ? patientProfileResult.Data : null;

        var appointments = await _appointments.GetForDoctorAsync(doctorId, ct: ct);
        var patientName = patientProfile?.FullName
            ?? appointments.FirstOrDefault(a => a.PatientId == patientId)?.PatientName
            ?? $"Patient #{patientId}";

        var model = new MedicalRecordsViewModel(
            patientId,
            patientName,
            result.Data,
            patientProfile);

        return View(model);
    }
}