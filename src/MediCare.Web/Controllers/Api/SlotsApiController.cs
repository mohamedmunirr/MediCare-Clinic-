using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers.Api;

// Owner: Mohamed. FullCalendar event feed: GET api/doctors/5/slots?start=...&end=...
[ApiController]
[Route("api/doctors/{doctorId:int}/slots")]
[Authorize(Roles = Roles.Patient)]
public class SlotsApiController : ControllerBase
{
    private readonly IAvailabilityService _availability;
    private readonly IClinicClock _clock;

    public SlotsApiController(IAvailabilityService availability, IClinicClock clock)
    {
        _availability = availability;
        _clock = clock;
    }

    [HttpGet]
    public async Task<IActionResult> Get(int doctorId, string start, string end, CancellationToken ct)
    {
        if (!TimeParsing.TryUtc(start, out var from) || !TimeParsing.TryUtc(end, out var to))
            return BadRequest(new { ErrorCode = ErrorCodes.Invalid, Message = "Invalid start or end." });

        var result = await _availability.GetSlotsAsync(doctorId, from, to, ct);
        if (!result.Success) return BadRequest(new { result.ErrorCode, result.Message });

        // start/end are clinic local time without an offset so the calendar shows clinic hours in any browser time zone.
        // The exact UTC value travels in extendedProps and is what the booking form posts back.
        var events = result.Data!.Select(s => new
        {
            id = s.StartUtc.ToString("O"),
            title = s.Available ? "Available" : "Booked",
            start = _clock.ToClinicTime(s.StartUtc).ToString("yyyy-MM-ddTHH:mm:ss"),
            end = _clock.ToClinicTime(s.EndUtc).ToString("yyyy-MM-ddTHH:mm:ss"),
            classNames = new[] { s.Available ? "slot-free" : "slot-booked" },
            extendedProps = new { available = s.Available, startUtc = s.StartUtc.ToString("O") }
        });
        return Ok(events);
    }
}
