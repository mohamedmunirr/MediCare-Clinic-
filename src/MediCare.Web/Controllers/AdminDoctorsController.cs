using MediCare.Data.Enums;
using MediCare.Services.AdminManagement;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf. Thin: the transition rules, status change and notification live in IAdminDoctorService.
[Authorize(Roles = Roles.Admin)]
[Route("Admin/Doctors")]
public class AdminDoctorsController : Controller
{
    private readonly IAdminDoctorService _admin;
    public AdminDoctorsController(IAdminDoctorService admin) => _admin = admin;

    [HttpGet("")]
    public async Task<IActionResult> Index(DoctorStatus? status, string? q, int? selected, CancellationToken ct)
    {
        var doctors = await _admin.ListAsync(status, q, ct);
        var pick = selected ?? doctors.FirstOrDefault()?.Id;
        var detail = pick is int id ? (await _admin.GetAsync(id, ct)).Data : null;
        var actions = detail is null ? Array.Empty<DoctorAdminAction>() : DoctorStatusTransitions.AllowedFrom(detail.Profile.Status);
        return View(new AdminDoctorsViewModel(doctors, status, q, detail, actions));
    }

    [HttpPost("{id:int}/{doctorAction}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Apply(int id, DoctorAdminAction doctorAction, DoctorStatus? status, string? q, CancellationToken ct)
    {
        var result = await _admin.ApplyAsync(id, doctorAction, User.GetUserId(), ct);
        if (result.Success)
            TempData.Success(doctorAction switch
            {
                DoctorAdminAction.Approve => "Doctor approved",
                DoctorAdminAction.Reject => "Registration rejected",
                DoctorAdminAction.Suspend => "Doctor suspended",
                _ => "Doctor reinstated"
            });
        else
            TempData.Error(result);
        return RedirectToAction(nameof(Index), new { status, q, selected = id });
    }
}
