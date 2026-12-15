using MediCare.Data.Enums;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Implementations.Booking;

// Owner: Mohamed. Slots = working hours (clinic time) - vacations - active appointments - the past.
public class AvailabilityService : IAvailabilityService
{
    private static readonly TimeSpan MaxRange = TimeSpan.FromDays(62);
    private readonly IWorkingHoursService _hours;
    private readonly IUnitOfWork _uow;
    private readonly IClinicClock _clock;

    public AvailabilityService(IWorkingHoursService hours, IUnitOfWork uow, IClinicClock clock)
    {
        _hours = hours;
        _uow = uow;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<SlotDto>>> GetSlotsAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        if (toUtc <= fromUtc || toUtc - fromUtc > MaxRange) return ServiceResult<IReadOnlyList<SlotDto>>.Fail(ErrorCodes.Invalid, "Invalid date range.");

        var schedule = await _hours.GetScheduleAsync(doctorId, ct);
        var slotMinutes = schedule.SlotMinutes > 0 ? schedule.SlotMinutes : 30;

        // Slots that are already taken. Rejected and Cancelled appointments free their slot.
        var existing = await _uow.Appointments.GetForDoctorAsync(doctorId, fromUtc, toUtc, null, ct);
        var taken = existing
            .Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.Completed)
            .Select(a => a.StartUtc)
            .ToHashSet();

        var now = _clock.UtcNow;
        var slots = new List<SlotDto>();
        var last = _clock.ClinicDate(toUtc);
        for (var date = _clock.ClinicDate(fromUtc); date <= last; date = date.AddDays(1))
        {
            var day = schedule.Weekly.FirstOrDefault(w => w.Day == date.DayOfWeek);
            if (day is null || day.IsOff || day.To <= day.From) continue;
            if (schedule.Vacations.Any(v => date >= v.From && date <= v.To)) continue;

            for (var t = day.From; t + TimeSpan.FromMinutes(slotMinutes) <= day.To; t += TimeSpan.FromMinutes(slotMinutes))
            {
                var startUtc = _clock.ToUtc(date, t);
                if (startUtc < fromUtc || startUtc >= toUtc) continue;
                var endUtc = _clock.ToUtc(date, t + TimeSpan.FromMinutes(slotMinutes));
                slots.Add(new SlotDto(startUtc, endUtc, startUtc > now && !taken.Contains(startUtc)));
            }
        }
        return ServiceResult<IReadOnlyList<SlotDto>>.Ok(slots);
    }

    public async Task<IReadOnlyList<SlotDto>> GetSlotsAsync(int doctorId, DateOnly date, CancellationToken ct = default)
    {
        var fromUtc = _clock.ToUtc(date, TimeSpan.Zero);
        var toUtc = _clock.ToUtc(date.AddDays(1), TimeSpan.Zero);
        var result = await GetSlotsAsync(doctorId, fromUtc, toUtc, ct);
        return result.Success && result.Data is not null ? result.Data : Array.Empty<SlotDto>();
    }

    public async Task<bool> IsSlotFreeAsync(int doctorId, DateTime startUtc, CancellationToken ct = default)
    {
        var r = await GetSlotsAsync(doctorId, startUtc, startUtc.AddMinutes(1), ct);
        return r.Success && r.Data!.Any(s => s.StartUtc == startUtc && s.Available);
    }
}
