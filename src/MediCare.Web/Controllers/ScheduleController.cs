using System.Globalization;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Dtos;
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

    private static readonly int[] AllowedSlotMinutes = { 10, 15, 20, 30, 45, 60 };

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveHours(
        SaveWorkingHoursInput input, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        if (!AllowedSlotMinutes.Contains(input.SlotMinutes))
        {
            TempData["ScheduleError"] = "Choose a valid slot length.";
            return RedirectToAction(nameof(Index));
        }

        if (input.Days is null || input.Days.Count != 7 ||
            input.Days.Select(d => d.Day).Distinct().Count() != 7)
        {
            TempData["ScheduleError"] = "Working hours must include all seven days.";
            return RedirectToAction(nameof(Index));
        }

        var weekly = new List<DayHoursDto>();

        foreach (var d in input.Days.OrderBy(x => x.Day))
        {
            var okFrom = TryParseTime(d.From, out var from);
            var okTo = TryParseTime(d.To, out var to);

            if (!d.IsOpen)
            {
                // Closed day: times are optional (the browser doesn't submit disabled inputs).
                weekly.Add(okFrom && okTo && from < to
                    ? new DayHoursDto(d.Day, from, to, true)
                    : new DayHoursDto(d.Day, TimeSpan.Zero, TimeSpan.Zero, true));
                continue;
            }

            if (!okFrom || !okTo)
            {
                TempData["ScheduleError"] = $"Enter a start and end time for {d.Day}.";
                return RedirectToAction(nameof(Index));
            }

            if (from >= to)
            {
                TempData["ScheduleError"] = $"On {d.Day}, the end time must be after the start time.";
                return RedirectToAction(nameof(Index));
            }

            if ((to - from).TotalMinutes < input.SlotMinutes)
            {
                TempData["ScheduleError"] = $"On {d.Day}, the working window is shorter than one {input.SlotMinutes}-minute slot.";
                return RedirectToAction(nameof(Index));
            }

            weekly.Add(new DayHoursDto(d.Day, from, to, false));
        }

        var result = await _workingHours.SaveWeeklyAsync(
            doctorId.Value, input.SlotMinutes, weekly, ct);

        if (!result.Success)
        {
            TempData["ScheduleError"] = result.Message ?? "Could not save working hours.";
            return RedirectToAction(nameof(Index));
        }

        var outside = await CountUpcomingOutsideHoursAsync(doctorId.Value, weekly, ct);

        TempData["DashboardMessage"] = outside > 0
            ? $"Working hours saved. {outside} upcoming appointment(s) fall outside the new hours — please review them."
            : "Working hours saved. Patients will only see slots inside these hours.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddVacation(
        DateOnly from, DateOnly to, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var today = DateOnly.FromDateTime(_clock.ToClinicTime(_clock.UtcNow));

        if (from > to)
        {
            TempData["ScheduleError"] = "The “From” date must be on or before the “To” date.";
            return RedirectToAction(nameof(Index));
        }

        if (to < today)
        {
            TempData["ScheduleError"] = "You can't block dates that are already in the past.";
            return RedirectToAction(nameof(Index));
        }

        var schedule = await _workingHours.GetScheduleAsync(doctorId.Value, ct);

        if (schedule.Vacations.Any(v => from <= v.To && to >= v.From))
        {
            TempData["ScheduleError"] = "These dates overlap a vacation you already blocked.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _workingHours.AddVacationAsync(doctorId.Value, from, to, ct);

        if (!result.Success)
        {
            TempData["ScheduleError"] = result.Message ?? "Could not block these days.";
            return RedirectToAction(nameof(Index));
        }

        var booked = await _appointments.GetForDoctorAsync(
            doctorId.Value,
            _clock.ToUtc(from.ToDateTime(TimeOnly.MinValue)),
            _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)),
            null,
            ct);

        var conflicts = booked.Count(a =>
            a.Status == AppointmentStatus.Pending ||
            a.Status == AppointmentStatus.Confirmed);

        TempData["DashboardMessage"] = conflicts > 0
            ? $"Days blocked. Note: {conflicts} existing appointment(s) fall in this range — reject or reschedule them."
            : "Days blocked. They are hidden from patient booking.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveVacation(int id, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var result = await _workingHours.RemoveVacationAsync(doctorId.Value, id, ct);

        if (result.Success)
            TempData["DashboardMessage"] = "Vacation removed. Those days are open for booking again.";
        else
            TempData["ScheduleError"] = result.Message ?? "Could not remove this vacation.";

        return RedirectToAction(nameof(Index));
    }

    private static bool TryParseTime(string? value, out TimeSpan time)
    {
        time = default;
        return !string.IsNullOrWhiteSpace(value) &&
               TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out time) &&
               time >= TimeSpan.Zero && time <= TimeSpan.FromDays(1);
    }

    private async Task<int> CountUpcomingOutsideHoursAsync(
        int doctorId, IReadOnlyList<DayHoursDto> weekly, CancellationToken ct)
    {
        var now = _clock.UtcNow;
        var upcoming = await _appointments.GetForDoctorAsync(
            doctorId, now, now.AddDays(90), null, ct);

        var rules = weekly.ToDictionary(w => w.Day);

        return upcoming.Count(a =>
        {
            if (a.Status != AppointmentStatus.Pending &&
                a.Status != AppointmentStatus.Confirmed) return false;

            var local = _clock.ToClinicTime(a.StartUtc);
            var end = _clock.ToClinicTime(a.EndUtc);

            if (!rules.TryGetValue(local.DayOfWeek, out var rule) || rule.IsOff) return true;

            return local.TimeOfDay < rule.From || end.TimeOfDay > rule.To;
        });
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