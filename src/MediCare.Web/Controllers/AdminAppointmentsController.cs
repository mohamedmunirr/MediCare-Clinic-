using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf
[Authorize(Roles = Roles.Admin)]
[Route("Admin/Appointments")]
public class AdminAppointmentsController : Controller
{
    private const int PageSize = 15;
    private readonly IAdminAppointmentService _admin;
    private readonly IClinicClock _clock;
    private readonly IPaymentService _payments;
    public AdminAppointmentsController(IAdminAppointmentService admin, IClinicClock clock, IPaymentService payments)
    {
        _admin = admin;
        _clock = clock;
        _payments = payments;
    }

    // from/to are clinic calendar days; "to" includes the whole day.
    [HttpGet("")]
    public async Task<IActionResult> Index(AppointmentStatus? status, DateOnly? from, DateOnly? to, string? q, int page = 1, CancellationToken ct = default)
    {
        var filter = new AppointmentFilter(status,
            from is DateOnly f ? _clock.ToUtc(f, TimeSpan.Zero) : null,
            to is DateOnly t ? _clock.ToUtc(t.AddDays(1), TimeSpan.Zero) : null,
            q, page, PageSize);
        var result = await _admin.ListAsync(filter, ct);
        var payments = await _payments.GetForAppointmentsAsync(result.Items.Select(a => a.Id), ct);
        return View(new AdminAppointmentsViewModel(result, status, from, to, q, payments));
    }

    [HttpPost("{id:int}/cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason, AppointmentStatus? status, DateOnly? from, DateOnly? to, string? q, int page = 1, CancellationToken ct = default)
    {
        var result = await _admin.CancelAsync(id, reason ?? "", User.GetUserId(), ct);
        if (result.Success) TempData.Success("Appointment cancelled. The patient and the doctor were notified.");
        else TempData.Error(result);
        return RedirectToAction(nameof(Index), new { status, from = from?.ToString("yyyy-MM-dd"), to = to?.ToString("yyyy-MM-dd"), q, page });
    }
}
