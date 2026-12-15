using System.Globalization;
using MediCare.Data.Enums;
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
public class ScheduleController : Controller
{
    private static readonly int[] AllowedSlotMinutes = { 15, 20, 30, 45, 60 };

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
        var weekStart = selectedDate.AddDays(-((int)selectedDate.DayOfWeek));
        var weekEnd = weekStart.AddDays(7);

        var schedule = await _workingHours.GetScheduleAsync(profile.Data.Id, ct);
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
    public async Task<IActionResult> Confirm(int id, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);
        if (!appointment.Success || appointment.Data!.DoctorId != doctorId)
            return NotFound();

        var result = await _appointments.ConfirmAsync(id, doctorId.Value, ct);
        if (result.Success) TempData.Success("Appointment confirmed successfully.");
        else TempData.Error(result);

        return RedirectToAction(nameof(Index), new { week = week?.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);
        if (!appointment.Success || appointment.Data!.DoctorId != doctorId)
            return NotFound();

        var result = await _appointments.RejectAsync(id, doctorId.Value, reason, ct);
        if (result.Success) TempData.Success("Appointment rejected.");
        else TempData.Error(result);

        return RedirectToAction(nameof(Index), new { week = week?.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(int id, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);
        if (!appointment.Success || appointment.Data!.DoctorId != doctorId)
            return NotFound();

        var result = await _appointments.CompleteAsync(id, ct);
        if (result.Success) TempData.Success("Appointment completed successfully.");
        else TempData.Error(result);

        return RedirectToAction(nameof(Index), new { week = week?.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleDay(DayOfWeek day, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var schedule = await _workingHours.GetScheduleAsync(doctorId.Value, ct);
        var updated = Enum.GetValues<DayOfWeek>()
            .Select(d =>
            {
                var existing = schedule.Weekly.FirstOrDefault(w => w.Day == d)
                    ?? new DayHoursDto(d, TimeSpan.FromHours(9), TimeSpan.FromHours(17), true);

                if (d != day) return existing;

                var nextOff = !existing.IsOff;
                if (!nextOff && (existing.To <= existing.From || existing.To == TimeSpan.Zero))
                {
                    return new DayHoursDto(d, TimeSpan.FromHours(9), TimeSpan.FromHours(17), false);
                }

                return existing with { IsOff = nextOff };
            })
            .ToList();

        var result = await _workingHours.SaveWeeklyAsync(doctorId.Value, schedule.SlotMinutes, updated, ct);
        if (result.Success) TempData.Success($"{day} working status updated.");
        else TempData.Error(result);

        return RedirectToAction(nameof(Index), new { week = week?.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveHours(SaveWorkingHoursInput input, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var redirectRoute = new { week = week?.ToString("yyyy-MM-dd") };

        if (!AllowedSlotMinutes.Contains(input.SlotMinutes))
        {
            TempData.Error("Choose a valid slot duration.");
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        if (input.Days is null || input.Days.Count != 7 || input.Days.Select(d => d.Day).Distinct().Count() != 7)
        {
            TempData.Error("Working hours must include all seven days.");
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        var weekly = new List<DayHoursDto>();
        foreach (var d in input.Days.OrderBy(x => x.Day))
        {
            var okFrom = TryParseTime(d.From, out var from);
            var okTo = TryParseTime(d.To, out var to);

            if (!d.IsOpen)
            {
                weekly.Add(okFrom && okTo && from < to
                    ? new DayHoursDto(d.Day, from, to, true)
                    : new DayHoursDto(d.Day, TimeSpan.FromHours(9), TimeSpan.FromHours(17), true));
                continue;
            }

            if (!okFrom || !okTo)
            {
                TempData.Error($"Enter both start and end times for {d.Day}.");
                return RedirectToAction(nameof(Index), redirectRoute);
            }

            if (from >= to)
            {
                TempData.Error($"On {d.Day}, end time must be after start time.");
                return RedirectToAction(nameof(Index), redirectRoute);
            }

            if ((to - from).TotalMinutes < input.SlotMinutes)
            {
                TempData.Error($"On {d.Day}, the working window is shorter than one {input.SlotMinutes}-minute slot.");
                return RedirectToAction(nameof(Index), redirectRoute);
            }

            weekly.Add(new DayHoursDto(d.Day, from, to, false));
        }

        var result = await _workingHours.SaveWeeklyAsync(doctorId.Value, input.SlotMinutes, weekly, ct);
        if (!result.Success)
        {
            TempData.Error(result);
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        var outside = await CountUpcomingOutsideHoursAsync(doctorId.Value, weekly, ct);
        TempData.Success(outside > 0
            ? $"Working hours saved. Note: {outside} upcoming appointment(s) fall outside the updated hours."
            : "Working hours saved.");

        return RedirectToAction(nameof(Index), redirectRoute);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddVacation(DateOnly from, DateOnly to, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var redirectRoute = new { week = week?.ToString("yyyy-MM-dd") };
        var today = DateOnly.FromDateTime(_clock.ToClinicTime(_clock.UtcNow));

        if (from > to)
        {
            TempData.Error("The 'From' date must be on or before the 'To' date.");
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        if (to < today)
        {
            TempData.Error("You cannot block dates that are already in the past.");
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        var schedule = await _workingHours.GetScheduleAsync(doctorId.Value, ct);
        if (schedule.Vacations.Any(v => from <= v.To && to >= v.From))
        {
            TempData.Error("These dates overlap with an already blocked vacation.");
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        var result = await _workingHours.AddVacationAsync(doctorId.Value, from, to, ct);
        if (!result.Success)
        {
            TempData.Error(result);
            return RedirectToAction(nameof(Index), redirectRoute);
        }

        var booked = await _appointments.GetForDoctorAsync(
            doctorId.Value,
            _clock.ToUtc(from.ToDateTime(TimeOnly.MinValue)),
            _clock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)),
            null,
            ct);

        var conflicts = booked.Count(a =>
            a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed);

        TempData.Success(conflicts > 0
            ? $"Vacation blocked. You still have {conflicts} active appointment(s) during those days."
            : "Vacation days blocked.");

        return RedirectToAction(nameof(Index), redirectRoute);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveVacation(int id, DateTime? week, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorId(ct);
        if (doctorId is null) return Forbid();

        var result = await _workingHours.RemoveVacationAsync(doctorId.Value, id, ct);
        if (result.Success) TempData.Success("Vacation removed.");
        else TempData.Error(result);

        return RedirectToAction(nameof(Index), new { week = week?.ToString("yyyy-MM-dd") });
    }

    private async Task<int?> GetCurrentDoctorId(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId))
            return null;

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);
        return profile.Success && profile.Data is not null
            ? profile.Data.Id
            : null;
    }

    private static bool TryParseTime(string? value, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value)) return false;

        return TimeSpan.TryParseExact(
            value.Trim(),
            new[] { @"hh\:mm", @"h\:mm", @"hh\:mm\:ss" },
            CultureInfo.InvariantCulture,
            out time);
    }

    private async Task<int> CountUpcomingOutsideHoursAsync(
        int doctorId,
        IReadOnlyList<DayHoursDto> weekly,
        CancellationToken ct)
    {
        var upcoming = await _appointments.GetForDoctorAsync(
            doctorId,
            _clock.UtcNow,
            _clock.UtcNow.AddDays(90),
            null,
            ct);

        var map = weekly.ToDictionary(w => w.Day, w => w);
        var count = 0;

        foreach (var a in upcoming)
        {
            if (a.Status != AppointmentStatus.Pending && a.Status != AppointmentStatus.Confirmed)
                continue;

            var start = _clock.ToClinicTime(a.StartUtc);
            var end = _clock.ToClinicTime(a.EndUtc);

            if (!map.TryGetValue(start.DayOfWeek, out var day) || day.IsOff ||
                start.TimeOfDay < day.From || end.TimeOfDay > day.To)
            {
                count++;
            }
        }

        return count;
    }
}

public sealed class SaveWorkingHoursInput
{
    public int SlotMinutes { get; set; } = 30;
    public List<WorkingDayInput> Days { get; set; } = new();
}

public sealed class WorkingDayInput
{
    public DayOfWeek Day { get; set; }
    public bool IsOpen { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
}