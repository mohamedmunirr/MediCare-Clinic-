using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf
[Authorize(Roles = Roles.Admin)]
[Route("Admin/Patients")]
public class AdminPatientsController : Controller
{
    private const int PageSize = 10;
    private readonly IAdminPatientService _admin;
    public AdminPatientsController(IAdminPatientService admin) => _admin = admin;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, bool? active, int page = 1, CancellationToken ct = default)
    {
        var result = await _admin.SearchAsync(q, active, page, PageSize, ct);
        var counts = await _admin.CountsAsync(ct);
        return View(new AdminPatientsViewModel(result, counts, q, active));
    }

    [HttpPost("{id:int}/access")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetAccess(int id, bool grant, string? q, bool? active, int page = 1, CancellationToken ct = default)
    {
        var result = await _admin.SetAccessAsync(id, grant, User.GetUserId(), ct);
        if (result.Success) TempData.Success(grant ? "Access restored" : "Patient access suspended");
        else TempData.Error(result);
        return RedirectToAction(nameof(Index), new { q, active, page });
    }
}
