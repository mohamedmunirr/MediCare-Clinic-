using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public class MyPatientsController : Controller
{
    private readonly IAppointmentService _appointments;
    private readonly IDoctorProfileService _doctorProfiles;

    public MyPatientsController(
        IAppointmentService appointments,
        IDoctorProfileService doctorProfiles)
    {
        _appointments = appointments;
        _doctorProfiles = doctorProfiles;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        if (!profile.Success || profile.Data is null)
            return NotFound("Doctor profile was not found.");

        var appointments = await _appointments.GetForDoctorAsync(
            profile.Data.Id, ct: ct);

        var patients = appointments
            .GroupBy(a => a.PatientId)
            .Select(g =>
            {
                var latest = g.OrderByDescending(a => a.StartUtc).First();

                return new MyPatientItemViewModel(
                    latest.PatientId,
                    latest.PatientName,
                    latest.StartUtc,
                    latest.Status,
                    g.Count()
                );
            })
            .OrderByDescending(p => p.LastAppointment)
            .ToList();

        return View(new MyPatientsViewModel(patients));
    }
}