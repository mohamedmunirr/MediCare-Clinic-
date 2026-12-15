using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize(Roles = Roles.Doctor)]
public class ScheduleController : Controller
{
    private readonly IDoctorProfileService _doctorProfiles;
    private readonly IWorkingHoursService _workingHours;
    private readonly IAppointmentService _appointments;
    private readonly IClinicClock _clock;

    public ScheduleController(
        IDoctorProfileService doctorProfiles,
        IWorkingHoursService workingHours,
        IAppointmentService appointments,
        IClinicClock clock)
    {
        _doctorProfiles = doctorProfiles;
        _workingHours = workingHours;
        _appointments = appointments;
        _clock = clock;
    }

    public async Task<IActionResult> Index(DateTime? week, CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        if (!profile.Success || profile.Data is null)
            return NotFound("Doctor profile was not found.");

        var today = _clock.ToClinicTime(_clock.UtcNow).Date;
        var selectedDate = (week ?? today).Date;

        var weekStart = selectedDate.AddDays(
            -((int)selectedDate.DayOfWeek));

        var weekEnd = weekStart.AddDays(7);

        var schedule = await _workingHours.GetScheduleAsync(
            profile.Data.Id, ct);

        var appointments = await _appointments.GetForDoctorAsync(
            profile.Data.Id,
            _clock.ToUtc(weekStart),
            _clock.ToUtc(weekEnd),
            null,
            ct);

        var model = new DoctorScheduleViewModel(
            schedule,
            appointments,
            weekStart,
            weekEnd);

        return View(model);
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(int id, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);

        if (!appointment.Success || appointment.Data!.DoctorId != doctorId)
            return NotFound();

        var result = await _appointments.ConfirmAsync(id, doctorId.Value, ct);

        TempData["DashboardMessage"] = result.Success
            ? "Appointment confirmed successfully."
            : result.Message ?? "Could not confirm appointment.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(
        int id, string? reason, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);

        if (!appointment.Success || appointment.Data!.DoctorId != doctorId)
            return NotFound();

        var result = await _appointments.RejectAsync(
            id, doctorId.Value, reason, ct);

        TempData["DashboardMessage"] = result.Success
            ? "Appointment rejected."
            : result.Message ?? "Could not reject appointment.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(int id, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);

        if (!appointment.Success || appointment.Data!.DoctorId != doctorId)
            return NotFound();

        var result = await _appointments.CompleteAsync(id, ct);

        TempData["DashboardMessage"] = result.Success
            ? "Appointment completed successfully."
            : result.Message ?? "Could not complete appointment.";

        return RedirectToAction(nameof(Index));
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