using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Mohamed. My Appointments: list, cancel, reschedule.
[Authorize(Roles = Roles.Patient)]
public class AppointmentsController : Controller
{
    private readonly IAppointmentService _appointments;
    private readonly IDoctorDiscoveryService _discovery;
    private readonly IClinicClock _clock;

    public AppointmentsController(IAppointmentService appointments, IDoctorDiscoveryService discovery, IClinicClock clock)
    {
        _appointments = appointments;
        _discovery = discovery;
        _clock = clock;
    }

    public async Task<IActionResult> Index(string tab = "upcoming", CancellationToken ct = default)
    {
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();

        var all = await _appointments.GetForPatientAsync(patientId.Value, null, ct);
        var now = _clock.UtcNow;
        var items = tab switch
        {
            "past" => all.Where(a => a.Status == AppointmentStatus.Completed || (a.StartUtc < now && a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)),
            "cancelled" => all.Where(a => a.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rejected),
            _ => all.Where(a => a.StartUtc >= now && a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)
        };
        var vm = new AppointmentsViewModel(tab is "past" or "cancelled" ? tab : "upcoming", items.ToList(), now);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();
        var result = await _appointments.CancelAsync(id, patientId.Value, ct);
        if (result.Success) TempData.Success("Your appointment was cancelled.");
        else TempData.Error(BookingMessages.For(result.ErrorCode));
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Appointments/Reschedule/{id:int}")]
    public async Task<IActionResult> Reschedule(int id, CancellationToken ct)
    {
        var appt = await _appointments.GetByIdAsync(id, ct);
        if (!appt.Success) return NotFound();
        if (appt.Data!.PatientId != User.GetPatientId()) return Forbid();
        var doctor = await _discovery.GetProfileAsync(appt.Data.DoctorId, ct);
        if (!doctor.Success) return NotFound();
        return View("~/Views/Book/Index.cshtml", new BookViewModel(doctor.Data!, Url.Content($"~/api/doctors/{appt.Data.DoctorId}/slots"), id));
    }

    [HttpPost("Appointments/Reschedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RescheduleConfirm(RescheduleInput input, CancellationToken ct)
    {
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();
        if (!ModelState.IsValid || !TimeParsing.TryUtc(input.Start, out var startUtc))
        {
            TempData.Error(BookingMessages.For(ErrorCodes.Invalid));
            return Redirect($"/Appointments/Reschedule/{input.AppointmentId}");
        }
        var result = await _appointments.RescheduleAsync(new RescheduleRequest(input.AppointmentId, patientId.Value, startUtc), ct);
        if (!result.Success)
        {
            TempData.Error(BookingMessages.For(result.ErrorCode));
            return Redirect($"/Appointments/Reschedule/{input.AppointmentId}");
        }
        TempData.Success("Your appointment was moved. The doctor will confirm the new time.");
        return RedirectToAction(nameof(Index));
    }
}
