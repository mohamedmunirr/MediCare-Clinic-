using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Natalie. Public doctor profile: details, fee, location, weekly working hours and upcoming open dates.
[AllowAnonymous]
public class DoctorProfilesController : Controller
{
    public const int LookaheadDays = 7;

    private readonly IDoctorDiscoveryService _discovery;
    private readonly IAvailabilityService _availability;
    private readonly IClinicClock _clock;
    private readonly ILogger<DoctorProfilesController> _log;

    public DoctorProfilesController(
        IDoctorDiscoveryService discovery,
        IAvailabilityService availability,
        IClinicClock clock,
        ILogger<DoctorProfilesController> log)
    {
        _discovery = discovery;
        _availability = availability;
        _clock = clock;
        _log = log;
    }

    [HttpGet]
    public async Task<IActionResult> Profile(int id, CancellationToken ct)
    {
        if (id <= 0)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View(DoctorProfilePageViewModel.Failed(
                "Doctor not found",
                "Check the doctor link or search for an approved specialist."));
        }

        ServiceResult<MediCare.Services.Contracts.Dtos.DoctorDetailsDto> result;
        try
        {
            result = await _discovery.GetProfileAsync(id, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load profile for doctor {DoctorId}", id);
            Response.StatusCode = StatusCodes.Status500InternalServerError;
            return View(DoctorProfilePageViewModel.Failed(
                "We could not load this doctor profile",
                ErrorMessages.Fallback));
        }

        if (!result.Success || result.Data is null)
        {
            var isNotFound = result.ErrorCode == ErrorCodes.NotFound;
            Response.StatusCode = isNotFound ? StatusCodes.Status404NotFound : StatusCodes.Status400BadRequest;
            return View(DoctorProfilePageViewModel.Failed(
                isNotFound ? "Doctor not found" : "We could not load this doctor profile",
                isNotFound
                    ? "This doctor profile is unavailable or has not been approved yet."
                    : ErrorMessages.For(result)));
        }

        var (availableDates, availabilityError) = await LoadUpcomingDatesAsync(id, ct);
        return View(new DoctorProfilePageViewModel(result.Data, availableDates, availabilityError));
    }

    private async Task<(IReadOnlyList<AvailableDateViewModel> Dates, string? Error)> LoadUpcomingDatesAsync(
        int doctorId, CancellationToken ct)
    {
        try
        {
            var now = _clock.UtcNow;
            var today = DateOnly.FromDateTime(_clock.ToClinicTime(now));
            var byDate = new SortedDictionary<DateOnly, List<DateTime>>();

            for (var offset = 0; offset < LookaheadDays; offset++)
            {
                var queryDate = today.AddDays(offset);
                var slots = await _availability.GetSlotsAsync(doctorId, queryDate, ct);
                foreach (var slot in slots)
                {
                    if (!slot.Available || slot.StartUtc <= now) continue;
                    var clinicDate = DateOnly.FromDateTime(_clock.ToClinicTime(slot.StartUtc));
                    if (!byDate.TryGetValue(clinicDate, out var list))
                    {
                        list = new List<DateTime>();
                        byDate[clinicDate] = list;
                    }
                    list.Add(slot.StartUtc);
                }
            }

            var dates = byDate
                .Select(kv => new AvailableDateViewModel(kv.Key, kv.Value.OrderBy(t => t).ToList()))
                .ToList();
            return (dates, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load availability for doctor {DoctorId}", doctorId);
            return (Array.Empty<AvailableDateViewModel>(), ErrorMessages.Fallback);
        }
    }
}
