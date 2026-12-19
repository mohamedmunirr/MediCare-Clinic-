using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf. Clinic overview (prototype: Admin > Analytics). Charts load from /api/admin/reports/*.
[Authorize(Roles = Roles.Admin)]
[Route("Admin/Overview")]
public class AdminOverviewController : Controller
{
    private readonly IAdminService _admin;
    private readonly IReportService _reports;
    private readonly IAdminDoctorService _doctors;
    private readonly IClinicClock _clock;
    private readonly ILogger<AdminOverviewController> _log;

    public AdminOverviewController(IAdminService admin, IReportService reports, IAdminDoctorService doctors, IClinicClock clock, ILogger<AdminOverviewController> log)
    {
        _log = log;
        _admin = admin;
        _reports = reports;
        _doctors = doctors;
        _clock = clock;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? year, CancellationToken ct)
    {
        var now = _clock.ToClinicTime(_clock.UtcNow);   // report years and months are Cairo clinic time
        var years = Enumerable.Range(0, 3).Select(i => now.Year - i).ToList();
        var y = year is int v && years.Contains(v) ? v : now.Year;
        var thisMonth = (await _reports.MonthlyAppointmentsAsync(now.Year, ct))[now.Month - 1].Count;
        var pending = await _doctors.ListAsync(DoctorStatus.Pending, null, ct);
        return View(new AdminOverviewViewModel(y, years, y == now.Year, thisMonth, await _admin.GetSummaryAsync(ct), pending));
    }

    // PDF or Excel of the same reports the page shows. /Admin/Reports/export?format=pdf|xlsx&year=2026
    [HttpGet("/Admin/Reports/export")]
    public async Task<IActionResult> Export(string? format, int? year, CancellationToken ct)
    {
        var y = year ?? _clock.ToClinicTime(_clock.UtcNow).Year;
        var result = await _reports.ExportAsync(format ?? "", y, ct);
        if (!result.Success || result.Data is null)
        {
            TempData.Error(result);
            return RedirectToAction(nameof(Index), new { year });
        }
        var pdf = ReportExporter.Normalize(format) == "pdf";
        _log.LogInformation("Admin {AdminUserId} {AdminAction} report {Year} as {Format}", User.GetUserId(), "Export", y, pdf ? "pdf" : "xlsx");
        return File(result.Data, pdf ? ReportExporter.PdfContentType : ReportExporter.XlsxContentType,
            $"medicare-report-{y}.{(pdf ? "pdf" : "xlsx")}");
    }
}
