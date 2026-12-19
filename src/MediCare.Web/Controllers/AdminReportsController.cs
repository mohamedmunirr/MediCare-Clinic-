using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf. JSON for the Overview charts (and anyone else who needs the numbers). Admin only, read-only.
//   GET /api/admin/reports/summary
//   GET /api/admin/reports/monthly?year=2026
//   GET /api/admin/reports/top-doctors?take=5
//   GET /api/admin/reports/top-specializations?take=5
//   GET /api/admin/reports/demographics
//   GET /api/admin/reports/revenue?year=2026
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/reports")]
[Produces("application/json")]
public class AdminReportsController : ControllerBase
{
    private const int MaxTake = 20;
    private readonly IReportService _reports;
    private readonly IAdminService _admin;
    private readonly IClinicClock _clock;

    public AdminReportsController(IReportService reports, IAdminService admin, IClinicClock clock)
    {
        _reports = reports;
        _admin = admin;
        _clock = clock;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary(CancellationToken ct) => Ok(await _admin.GetSummaryAsync(ct));

    [HttpGet("monthly")]
    public async Task<IActionResult> Monthly(int? year, CancellationToken ct) =>
        ValidYear(year, out var y, _clock) ? Ok(await _reports.MonthlyAppointmentsAsync(y, ct)) : BadYear();

    [HttpGet("top-doctors")]
    public async Task<IActionResult> TopDoctors(int take = 5, CancellationToken ct = default) =>
        Ok(await _reports.TopDoctorsAsync(Math.Clamp(take, 1, MaxTake), ct));

    [HttpGet("top-specializations")]
    public async Task<IActionResult> TopSpecializations(int take = 5, CancellationToken ct = default) =>
        Ok(await _reports.TopSpecializationsAsync(Math.Clamp(take, 1, MaxTake), ct));

    [HttpGet("demographics")]
    public async Task<IActionResult> Demographics(CancellationToken ct) => Ok(await _reports.DemographicsAsync(ct));

    [HttpGet("revenue")]
    public async Task<IActionResult> Revenue(int? year, CancellationToken ct) =>
        ValidYear(year, out var y, _clock) ? Ok(await _reports.RevenueAsync(y, ct)) : BadYear();

    internal static bool ValidYear(int? year, out int value, IClinicClock? clock = null)
    {
        if (year is null)
        {
            clock ??= new ClinicClock();
            year = clock.ToClinicTime(clock.UtcNow).Year;   // the clinic's calendar year, not the server's UTC year
        }
        value = year.Value;
        return value is >= 2000 and <= 2100;
    }

    private IActionResult BadYear() => Problem(statusCode: 400, title: "Invalid year", detail: "Use a year between 2000 and 2100.");
}
