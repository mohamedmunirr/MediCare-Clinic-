using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

/// <summary>
/// Notification endpoints used by the prototype-style bell popover.
/// There is intentionally no standalone Notifications page: the inbox is shown from the header bell,
/// while preferences are edited inside the patient's My Profile page.
/// </summary>
[Authorize]
public sealed class NotificationsController : Controller
{
    private const int BellPageSize = 8;
    private readonly INotificationService _notifications;

    public NotificationsController(INotificationService notifications) => _notifications = notifications;

    /// <summary>Returns the newest notifications for the signed-in user for the header popover.</summary>
    [HttpGet]
    public async Task<IActionResult> Recent(CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

        var page = await _notifications.GetInboxAsync(
            userId,
            new NotificationFilter(Type: null, UnreadOnly: false, Page: 1, PageSize: BellPageSize),
            ct);
        var unreadCount = await _notifications.UnreadCountAsync(userId, ct);

        return Json(new
        {
            count = unreadCount,
            items = page.Items.Select(item => new
            {
                id = item.Id,
                type = item.Type.ToString(),
                title = item.Title,
                body = item.Body,
                link = item.Link,
                isRead = item.IsRead,
                createdAtUtc = item.CreatedAtUtc
            })
        });
    }

    /// <summary>Legacy URL compatibility: the old inbox page has been replaced by the bell popover.</summary>
    [HttpGet]
    public IActionResult Index()
    {
        if (User.IsInRole(MediCare.Services.Contracts.Common.Roles.Patient))
            return RedirectToAction("Patient", "Dashboard");
        if (User.IsInRole(MediCare.Services.Contracts.Common.Roles.Doctor))
            return RedirectToAction("Doctor", "Dashboard");
        if (User.IsInRole(MediCare.Services.Contracts.Common.Roles.Admin))
            return RedirectToAction("Admin", "Dashboard");
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
        if (id <= 0) return BadRequest(new { message = "A valid notification id is required." });

        await _notifications.MarkReadAsync(userId, id, ct);
        return Json(new { success = true, count = await _notifications.UnreadCountAsync(userId, ct) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

        await _notifications.MarkAllReadAsync(userId, ct);
        return Json(new { success = true, count = await _notifications.UnreadCountAsync(userId, ct) });
    }

    /// <summary>Legacy URL compatibility; preferences now live inside My Profile.</summary>
    [HttpGet]
    public IActionResult Preferences()
    {
        if (User.IsInRole(MediCare.Services.Contracts.Common.Roles.Patient))
            return RedirectToAction("Index", "PatientProfile");
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Preferences(NotificationPreferencesEditViewModel model, CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Forbid();

        if (!ModelState.IsValid)
        {
            TempData.Error("Notification preferences could not be saved. Please review the submitted values.");
            return RedirectToAction("Index", "PatientProfile");
        }

        await _notifications.SetPreferencesAsync(userId,
            new NotificationPreferenceDto(model.Sms, model.Email, model.Reminder, model.InApp), ct);
        TempData.Success("Notification preferences were saved.");

        if (Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl!);
        return RedirectToAction("Index", "PatientProfile");
    }

    [HttpGet]
    public async Task<IActionResult> UnreadCount(CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
        return Json(new { count = await _notifications.UnreadCountAsync(userId, ct) });
    }
}
