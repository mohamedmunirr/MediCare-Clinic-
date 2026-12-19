using System.Globalization;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Online video consultation room. Only the appointment's own patient or doctor can open it, and only for an
// active (Pending or Confirmed) online appointment; the doctor must confirm a pending request first.
// The SignalR hub enforces the same rule (VideoRoomPolicy).
[Authorize(Roles = Roles.Patient + "," + Roles.Doctor)]
public class ConsultationsController : Controller
{
    private readonly IAppointmentService _appointments;
    private readonly IClinicClock _clock;

    public ConsultationsController(IAppointmentService appointments, IClinicClock clock)
    {
        _appointments = appointments;
        _clock = clock;
    }

    [HttpGet("Consultations/Room/{id:int}")]
    public async Task<IActionResult> Room(int id, CancellationToken ct)
    {
        var result = await _appointments.GetByIdAsync(id, ct);
        if (!result.Success || result.Data is null) return NotFound();

        var appointment = result.Data;
        var decision = VideoRoomPolicy.Authorize(appointment, User);
        if (!decision.IsOwner) return Forbid();

        var backUrl = decision.Role == Roles.Doctor ? "/Dashboard/Doctor" : "/Appointments";
        if (!decision.IsOnline)
        {
            TempData.Error("This appointment is an in-clinic visit, so there is no video room.");
            return Redirect(backUrl);
        }
        if (!decision.IsActive)
        {
            TempData.Error("This consultation is no longer active, so the video room is closed.");
            return Redirect(backUrl);
        }
        if (decision.RequiresDoctorConfirmation)
        {
            TempData.Error(decision.DenialReason ?? "Confirm this appointment request before joining the video consultation.");
            return Redirect(backUrl);
        }

        var local = _clock.ToClinicTime(appointment.StartUtc)
            .ToString("dddd d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        return View(new VideoRoomViewModel(appointment.Id, appointment.BookingReference, decision.Role,
            decision.SelfName, decision.OtherName, local, backUrl, appointment.PatientId));
    }
}
