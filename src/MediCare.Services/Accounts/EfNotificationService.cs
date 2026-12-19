using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Accounts;

/// <summary>Persists the inbox and preferences. External delivery uses the configured notifier/senders.</summary>
public sealed class EfNotificationService : INotificationService
{
    private readonly ApplicationDbContext _db;
    private readonly IRealtimeNotifier _realtime;
    private readonly ISmsSender _sms;
    private readonly IEmailSender _email;
    private readonly IClinicSettingsService? _settings;
    private readonly ILogger<EfNotificationService> _log;

    public EfNotificationService(ApplicationDbContext db, IRealtimeNotifier realtime, ISmsSender sms,
        IEmailSender email, ILogger<EfNotificationService> log, IClinicSettingsService? settings = null)
    {
        _db = db;
        _realtime = realtime;
        _sms = sms;
        _email = email;
        _log = log;
        _settings = settings;
    }

    // Contract requirement: notification failures must never fail the feature that published the event.
    public async Task PublishAsync(NotificationRequest request, CancellationToken ct = default)
    {
        // A user who switched reminders off receives no reminder at all (no inbox item, no push/SMS/email).
        try
        {
            if (request.Type == NotificationType.AppointmentReminder)
            {
                var reminderPreferences = await GetPreferencesAsync(request.UserId, ct);
                if (!reminderPreferences.Reminder)
                {
                    _log.LogInformation("Reminder skipped for user {UserId}: reminders are turned off.", request.UserId);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not read reminder preference for user {UserId}; delivering the reminder.", request.UserId);
        }

        try
        {
            _db.Notifications.Add(new Notification
            {
                UserId = request.UserId,
                Type = request.Type,
                Title = request.Title,
                Body = request.Body,
                Link = request.Link,
                IsRead = false,
                CreatedAtUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not persist notification for user {UserId}.", request.UserId);
            return;
        }

        // Admin Settings can switch external channels off for everyone; missing settings keep both on.
        var smsEnabled = true;
        var emailEnabled = true;
        if (_settings is not null)
        {
            try
            {
                var settings = await _settings.GetAsync(ct);
                smsEnabled = settings.SmsEnabled;
                emailEnabled = settings.EmailEnabled;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning(ex, "Clinic notification settings could not be read; external channels stay enabled.");
            }
        }

        try
        {
            var preferences = await GetPreferencesAsync(request.UserId, ct);
            if (preferences.InApp)
                await TrySendAsync("in-app", request.UserId, () => _realtime.PushAsync(request.UserId, request.Title, request.Body, request.Link, ct));
            if (preferences.Sms && smsEnabled)
                await TrySendAsync("SMS", request.UserId, () => _sms.SendAsync(request.UserId, request.Body, ct));
            if (preferences.Email && emailEnabled)
                await TrySendAsync("email", request.UserId, () => _email.SendAsync(request.UserId, request.Title, request.Body, ct));
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Notification delivery pipeline failed for user {UserId}; the inbox item remains saved.", request.UserId);
        }
    }

    public async Task<PagedResult<NotificationDto>> GetInboxAsync(string userId, NotificationFilter filter, CancellationToken ct = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var query = _db.Notifications.AsNoTracking().Where(x => x.UserId == userId);
        if (filter.Type is not null) query = query.Where(x => x.Type == filter.Type.Value);
        if (filter.UnreadOnly == true) query = query.Where(x => !x.IsRead);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new NotificationDto(x.Id, x.Type, x.Title, x.Body, x.Link, x.IsRead, x.CreatedAtUtc))
            .ToListAsync(ct);
        return new PagedResult<NotificationDto>(items, total, page, pageSize);
    }

    public async Task MarkReadAsync(string userId, int notificationId, CancellationToken ct = default)
    {
        var notification = await _db.Notifications.SingleOrDefaultAsync(x => x.Id == notificationId && x.UserId == userId, ct);
        if (notification is null || notification.IsRead) return;
        notification.IsRead = true;
        await _db.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        var unread = await _db.Notifications.Where(x => x.UserId == userId && !x.IsRead).ToListAsync(ct);
        if (unread.Count == 0) return;
        foreach (var notification in unread) notification.IsRead = true;
        await _db.SaveChangesAsync(ct);
    }

    public Task<int> UnreadCountAsync(string userId, CancellationToken ct = default) =>
        _db.Notifications.CountAsync(x => x.UserId == userId && !x.IsRead, ct);

    public async Task<NotificationPreferenceDto> GetPreferencesAsync(string userId, CancellationToken ct = default)
    {
        var preference = await _db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
        return preference is null
            ? new NotificationPreferenceDto(true, true, true, true)
            : new NotificationPreferenceDto(preference.SmsEnabled, preference.EmailEnabled, preference.ReminderEnabled, preference.InAppEnabled);
    }

    public async Task SetPreferencesAsync(string userId, NotificationPreferenceDto preferences, CancellationToken ct = default)
    {
        var entity = await _db.NotificationPreferences.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (entity is null)
        {
            entity = new NotificationPreference { UserId = userId };
            _db.NotificationPreferences.Add(entity);
        }
        entity.SmsEnabled = preferences.Sms;
        entity.EmailEnabled = preferences.Email;
        entity.ReminderEnabled = preferences.Reminder;
        entity.InAppEnabled = preferences.InApp;
        await _db.SaveChangesAsync(ct);
    }

    private async Task TrySendAsync(string channel, string userId, Func<Task> send)
    {
        try { await send(); }
        catch (Exception ex) { _log.LogError(ex, "{Channel} notification failed for user {UserId}.", channel, userId); }
    }
}
