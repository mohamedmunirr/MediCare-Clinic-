using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Discovery;

// Owner: Natalie. Real IDoctorDiscoveryService: the Find a doctor page and the doctor profile read from it.
//  - Only Approved doctors are ever returned. The UI does not need to filter.
//  - Name and city match any part of the text, ignoring case. The specialization filter matches any of the doctor's specializations.
//  - Availability comes from IAvailabilityService (Fake today, Mohamed's real one later), so this service never reads working hours itself.
//  - Without a date, each card shows the next open slot within NextSlotLookaheadDays.
//    With a date, only doctors who have an open slot that day are listed, and the card shows that day's first open slot.
// Unexpected failures (database down) are not caught here: they surface to the caller, which shows its error state.
public class DoctorDiscoveryService : IDoctorDiscoveryService
{
    public const int DefaultPageSize = 12;
    public const int MaxPageSize = 50;
    public const int MaxPage = 10_000;
    public const int NextSlotLookaheadDays = 14;
    private const int MaxCandidatesForDateFilter = 500;
    private const int MaxTextLength = 100;

    private readonly IUnitOfWork _uow;
    private readonly IAvailabilityService _availability;
    private readonly IClinicClock _clock;
    private readonly ILogger<DoctorDiscoveryService> _log;

    public DoctorDiscoveryService(IUnitOfWork uow, IAvailabilityService availability, IClinicClock clock, ILogger<DoctorDiscoveryService> log)
    {
        _uow = uow;
        _availability = availability;
        _clock = clock;
        _log = log;
    }

    public async Task<ServiceResult<PagedResult<DoctorCardDto>>> SearchAsync(DoctorFilter filter, CancellationToken ct = default)
    {
        filter ??= new DoctorFilter();
        var name = Clean(filter.Name);
        var city = Clean(filter.City);
        var page = Math.Clamp(filter.Page, 1, MaxPage);
        var pageSize = filter.PageSize <= 0 ? DefaultPageSize : Math.Min(filter.PageSize, MaxPageSize);

        PagedResult<DoctorCardDto> result;
        if (filter.Date is DateOnly date)
        {
            result = await SearchByDateAsync(name, filter.SpecializationId, city, date, page, pageSize, ct);
        }
        else
        {
            var (doctors, total) = await _uow.Doctors.SearchApprovedAsync(name, filter.SpecializationId, city, page, pageSize, ct);
            var today = ClinicToday();
            var cards = new List<DoctorCardDto>(doctors.Count);
            foreach (var doctor in doctors)
                cards.Add(ToCard(doctor, await NextOpenSlotAsync(doctor.Id, today, ct)));
            result = new PagedResult<DoctorCardDto>(cards, total, page, pageSize);
        }

        _log.LogDebug("Doctor search found {Total} doctors, page {Page} of size {PageSize}, date filter {HasDate}",
            result.Total, result.Page, result.PageSize, filter.Date is not null);
        return ServiceResult<PagedResult<DoctorCardDto>>.Ok(result);
    }

    public async Task<ServiceResult<DoctorDetailsDto>> GetProfileAsync(int doctorId, CancellationToken ct = default)
    {
        var doctor = await _uow.Doctors.GetWithDetailsAsync(doctorId, ct);
        if (doctor is null || doctor.Status != DoctorStatus.Approved)
            return ServiceResult<DoctorDetailsDto>.Fail(ErrorCodes.NotFound);

        var weekly = doctor.WorkingHours
            .OrderBy(w => w.Day)
            .Select(w => new DayHoursDto(w.Day, w.StartTime, w.EndTime, w.IsOff))
            .ToList();

        // ImageUrl stays empty until profile pictures are served from a public URL (ProfileImagePath is a storage path, not a URL).
        return ServiceResult<DoctorDetailsDto>.Ok(new DoctorDetailsDto(
        doctor.Id, doctor.User.FullName, PrimarySpecialty(doctor), doctor.City, doctor.Hospital, doctor.Bio,
        doctor.ConsultationFee, doctor.SlotMinutes, doctor.YearsExperience, doctor.ProfileImagePath, weekly));
    }

    private async Task<PagedResult<DoctorCardDto>> SearchByDateAsync(
        string? name, int? specializationId, string? city, DateOnly date, int page, int pageSize, CancellationToken ct)
    {
        // Availability is not a database column, so filter by it first and page afterwards. Sequential on purpose: one DbContext per request.
        var candidates = await _uow.Doctors.ListApprovedAsync(name, specializationId, city, MaxCandidatesForDateFilter, ct);
        var matches = new List<(DoctorProfile Doctor, DateTime FirstOpenUtc)>();
        foreach (var doctor in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var first = EarliestOpen(await _availability.GetSlotsAsync(doctor.Id, date, ct));
            if (first is DateTime open) matches.Add((doctor, open));
        }

        var items = matches.Skip((page - 1) * pageSize).Take(pageSize).Select(m => ToCard(m.Doctor, m.FirstOpenUtc)).ToList();
        return new PagedResult<DoctorCardDto>(items, matches.Count, page, pageSize);
    }

    private async Task<DateTime?> NextOpenSlotAsync(int doctorId, DateOnly today, CancellationToken ct)
    {
        for (var day = 0; day < NextSlotLookaheadDays; day++)
        {
            var first = EarliestOpen(await _availability.GetSlotsAsync(doctorId, today.AddDays(day), ct));
            if (first is not null) return first;
        }
        return null;
    }

    // Open means: marked available and not already in the past.
    private DateTime? EarliestOpen(IReadOnlyList<SlotDto> slots)
    {
        var now = _clock.UtcNow;
        DateTime? first = null;
        foreach (var slot in slots)
            if (slot.Available && slot.StartUtc > now && (first is null || slot.StartUtc < first)) first = slot.StartUtc;
        return first;
    }

    private DateOnly ClinicToday() => DateOnly.FromDateTime(_clock.ToClinicTime(_clock.UtcNow));

    private static DoctorCardDto ToCard(DoctorProfile doctor, DateTime? nextSlotUtc) =>
    new(doctor.Id, doctor.User.FullName, PrimarySpecialty(doctor), doctor.City, doctor.ConsultationFee, nextSlotUtc, doctor.ProfileImagePath);

    private static string PrimarySpecialty(DoctorProfile doctor) =>
        doctor.DoctorSpecializations
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.Specialization.Name)
            .Select(x => x.Specialization.Name)
            .FirstOrDefault() ?? "";

    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        return trimmed.Length > MaxTextLength ? trimmed[..MaxTextLength] : trimmed;
    }
}
