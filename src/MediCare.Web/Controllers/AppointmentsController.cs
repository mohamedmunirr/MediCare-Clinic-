using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Mohamed. My Appointments: list, cancel, reschedule. Details is also opened from notification links,
// so the appointment's own doctor may use that action too.
[Authorize(Roles = Roles.Patient + "," + Roles.Doctor)]
public class AppointmentsController : Controller
{
    private readonly IAppointmentService _appointments;
    private readonly IPaymentService _payments;
    private readonly IDoctorDiscoveryService _discovery;
    private readonly IClinicClock _clock;

    public AppointmentsController(IAppointmentService appointments, IPaymentService payments, IDoctorDiscoveryService discovery, IClinicClock clock)
    {
        _appointments = appointments;
        _payments = payments;
        _discovery = discovery;
        _clock = clock;
    }

    [Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Index(string tab = "upcoming", CancellationToken ct = default)
    {
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();

        var all = await _appointments.GetForPatientAsync(patientId.Value, null, ct);
        var now = _clock.UtcNow;
        var items = (tab switch
        {
            "past" => all.Where(a => a.Status == AppointmentStatus.Completed || (a.EndUtc <= now && a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)),
            "cancelled" => all.Where(a => a.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rejected),
            _ => all.Where(a => a.EndUtc > now && a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)
        }).ToList();
        var payments = await _payments.GetForAppointmentsAsync(items.Select(a => a.Id), ct);
        var vm = new AppointmentsViewModel(tab is "past" or "cancelled" ? tab : "upcoming", items, now, payments);
        return View(vm);
    }

    // Notification links (appointment updates) open here: joinable online visits go straight to the video room
    // (the doctor must confirm a pending request first); otherwise the owner is sent to the list that contains the
    // visit. Non-owners are denied.
    [HttpGet("Appointments/Details/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var result = await _appointments.GetByIdAsync(id, ct);
        if (!result.Success || result.Data is null) return NotFound();

        var appointment = result.Data;
        var isPatientOwner = User.IsInRole(Roles.Patient) && User.GetPatientId() == appointment.PatientId;
        var isDoctorOwner = User.IsInRole(Roles.Doctor) && User.GetDoctorId() == appointment.DoctorId;
        if (!isPatientOwner && !isDoctorOwner) return Forbid();

        if (VideoRoomPolicy.Authorize(appointment, User).CanJoin)
            return Redirect($"/Consultations/Room/{appointment.Id}");

        if (isDoctorOwner) return Redirect("/Dashboard/Doctor");

        var now = _clock.UtcNow;
        var tab = appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rejected ? "cancelled"
            : appointment.Status == AppointmentStatus.Completed || appointment.EndUtc <= now ? "past"
            : "upcoming";
        return Redirect($"/Appointments?tab={tab}");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Patient)]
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
    [Authorize(Roles = Roles.Patient)]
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
    [Authorize(Roles = Roles.Patient)]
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
