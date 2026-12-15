using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Tests.Helpers;

// Owner: Natalie. Scripted IAvailabilityService: you say which slots a doctor has on a day, and it records every call.
// Lets a test control availability without the Fake store or the real working-hours service.
public sealed class StubAvailabilityService : IAvailabilityService
{
    private readonly Dictionary<(int DoctorId, DateOnly Date), List<SlotDto>> _slots = new();

    public List<(int DoctorId, DateOnly Date)> Calls { get; } = new();

    // Adds open 30-minute slots starting at the given UTC times.
    public StubAvailabilityService Open(int doctorId, DateOnly date, params DateTime[] startsUtc)
    {
        foreach (var start in startsUtc) Add(doctorId, date, new SlotDto(start, start.AddMinutes(30), true));
        return this;
    }

    public StubAvailabilityService Add(int doctorId, DateOnly date, SlotDto slot)
    {
        if (!_slots.TryGetValue((doctorId, date), out var list)) _slots[(doctorId, date)] = list = new List<SlotDto>();
        list.Add(slot);
        return this;
    }

    public async Task<ServiceResult<IReadOnlyList<SlotDto>>> GetSlotsAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var all = new List<SlotDto>();
        for (var d = DateOnly.FromDateTime(fromUtc); d <= DateOnly.FromDateTime(toUtc); d = d.AddDays(1))
        {
            var daySlots = await GetSlotsAsync(doctorId, d, ct);
            all.AddRange(daySlots.Where(s => s.StartUtc >= fromUtc && s.StartUtc < toUtc));
        }
        return ServiceResult<IReadOnlyList<SlotDto>>.Ok(all);
    }

    public Task<IReadOnlyList<SlotDto>> GetSlotsAsync(int doctorId, DateOnly date, CancellationToken ct = default)
    {
        Calls.Add((doctorId, date));
        IReadOnlyList<SlotDto> result = _slots.TryGetValue((doctorId, date), out var list) ? list.ToList() : new List<SlotDto>();
        return Task.FromResult(result);
    }

    public async Task<bool> IsSlotFreeAsync(int doctorId, DateTime startUtc, CancellationToken ct = default) =>
        (await GetSlotsAsync(doctorId, DateOnly.FromDateTime(startUtc), ct)).Any(s => s.StartUtc == startUtc && s.Available);
}
