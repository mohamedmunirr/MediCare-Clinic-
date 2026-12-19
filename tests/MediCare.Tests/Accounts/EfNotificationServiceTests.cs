using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Accounts;

public class EfNotificationServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ApplicationDbContext _db = null!;
    private RecordingRealtimeNotifier _realtime = null!;
    private RecordingSmsSender _sms = null!;
    private RecordingEmailSender _email = null!;
    private StubSettings _settings = null!;
    private EfNotificationService _service = null!;
    private const string UserId = "notification-user";

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        _db.Users.Add(new ApplicationUser
        {
            Id = UserId, UserName = "notify@example.test", NormalizedUserName = "NOTIFY@EXAMPLE.TEST",
            Email = "notify@example.test", NormalizedEmail = "NOTIFY@EXAMPLE.TEST", FullName = "Notify User",
            SecurityStamp = Guid.NewGuid().ToString()
        });
        _db.NotificationPreferences.Add(new NotificationPreference
        {
            UserId = UserId, InAppEnabled = false, SmsEnabled = false, EmailEnabled = true, ReminderEnabled = false
        });
        await _db.SaveChangesAsync();
        _realtime = new RecordingRealtimeNotifier();
        _sms = new RecordingSmsSender();
        _email = new RecordingEmailSender();
        _settings = new StubSettings();
        _service = new EfNotificationService(_db, _realtime, _sms, _email, NullLogger<EfNotificationService>.Instance, _settings);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Publish_saves_inbox_and_only_dispatches_enabled_channels()
    {
        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "Test", "Body", "/test"));

        Assert.Equal(1, await _db.Notifications.CountAsync(x => x.UserId == UserId));
        Assert.Equal(0, _realtime.Count);
        Assert.Equal(0, _sms.Count);
        Assert.Equal(1, _email.Count);
        Assert.Equal(1, await _service.UnreadCountAsync(UserId));
    }

    [Fact]
    public async Task Inbox_filter_mark_read_and_mark_all_read_are_user_scoped()
    {
        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "One", "Body"));
        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.AppointmentConfirmed, "Two", "Body"));
        await _db.SaveChangesAsync();
        var otherUser = new ApplicationUser
        {
            Id = "another-user", UserName = "other@example.test", NormalizedUserName = "OTHER@EXAMPLE.TEST",
            Email = "other@example.test", NormalizedEmail = "OTHER@EXAMPLE.TEST", FullName = "Other User",
            SecurityStamp = Guid.NewGuid().ToString()
        };
        _db.Users.Add(otherUser);
        await _db.SaveChangesAsync();
        _db.Notifications.Add(new Notification { UserId = otherUser.Id, Type = NotificationType.System, Title = "Private", Body = "Other" });
        await _db.SaveChangesAsync();

        var filtered = await _service.GetInboxAsync(UserId, new NotificationFilter(NotificationType.System, UnreadOnly: true));
        Assert.Single(filtered.Items);
        Assert.Equal("One", filtered.Items[0].Title);

        await _service.MarkReadAsync(UserId, filtered.Items[0].Id);
        Assert.Equal(1, await _service.UnreadCountAsync(UserId));
        await _service.MarkAllReadAsync(UserId);
        Assert.Equal(0, await _service.UnreadCountAsync(UserId));
        Assert.Equal(1, await _service.UnreadCountAsync(otherUser.Id));
    }

    [Fact]
    public async Task Failed_delivery_does_not_remove_saved_inbox_item_or_throw()
    {
        _email.ShouldThrow = true;
        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "Saved", "Body"));
        Assert.Equal(1, await _db.Notifications.CountAsync(x => x.UserId == UserId));
    }

    [Fact]
    public async Task Reminder_is_skipped_completely_when_reminders_are_turned_off()
    {
        // Seeded preference: ReminderEnabled = false (email still on).
        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.AppointmentReminder, "Reminder", "Tomorrow 10:00"));

        Assert.Equal(0, await _db.Notifications.CountAsync(x => x.UserId == UserId));
        Assert.Equal(0, _email.Count);
        Assert.Equal(0, _sms.Count);
        Assert.Equal(0, _realtime.Count);
    }

    [Fact]
    public async Task Reminder_is_delivered_once_the_user_turns_reminders_on()
    {
        await _service.SetPreferencesAsync(UserId, new NotificationPreferenceDto(Sms: true, Email: true, Reminder: true, InApp: true));

        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.AppointmentReminder, "Reminder", "Tomorrow 10:00"));

        Assert.Equal(1, await _db.Notifications.CountAsync(x => x.UserId == UserId));
        Assert.Equal(1, _email.Count);
        Assert.Equal(1, _sms.Count);
        Assert.Equal(1, _realtime.Count);
    }

    [Fact]
    public async Task Missing_preference_row_uses_defaults_with_everything_enabled()
    {
        var defaults = await _service.GetPreferencesAsync("user-without-preferences");
        Assert.True(defaults.Sms && defaults.Email && defaults.Reminder && defaults.InApp);
    }

    [Fact]
    public async Task In_app_delivery_forwards_the_notification_link_to_the_realtime_toast()
    {
        await _service.SetPreferencesAsync(UserId, new NotificationPreferenceDto(Sms: false, Email: false, Reminder: true, InApp: true));

        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "Open me", "Body", "/Consultations/Room/14"));

        Assert.Equal(1, _realtime.Count);
        Assert.Equal("/Consultations/Room/14", _realtime.LastLink);
        Assert.Equal(0, _sms.Count);
        Assert.Equal(0, _email.Count);
    }

    [Theory]
    [InlineData(false, true, 0, 1)]
    [InlineData(true, false, 1, 0)]
    public async Task Global_settings_disable_external_channels_independently(
        bool smsEnabled, bool emailEnabled, int expectedSms, int expectedEmail)
    {
        await _service.SetPreferencesAsync(UserId, new NotificationPreferenceDto(Sms: true, Email: true, Reminder: true, InApp: true));
        _settings.Current = _settings.Current with { SmsEnabled = smsEnabled, EmailEnabled = emailEnabled };

        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "Gated", "Body", "/test"));

        Assert.Equal(1, await _db.Notifications.CountAsync(x => x.UserId == UserId));
        Assert.Equal(1, _realtime.Count);
        Assert.Equal(expectedSms, _sms.Count);
        Assert.Equal(expectedEmail, _email.Count);
    }

    [Fact]
    public async Task Global_settings_off_still_keeps_inbox_and_in_app_delivery()
    {
        await _service.SetPreferencesAsync(UserId, new NotificationPreferenceDto(Sms: true, Email: true, Reminder: true, InApp: true));
        _settings.Current = _settings.Current with { SmsEnabled = false, EmailEnabled = false };

        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "Inbox only", "Body"));

        Assert.Equal(1, await _db.Notifications.CountAsync(x => x.UserId == UserId));
        Assert.Equal(1, await _service.UnreadCountAsync(UserId));
        Assert.Equal(1, _realtime.Count);
        Assert.Equal(0, _sms.Count);
        Assert.Equal(0, _email.Count);
    }

    [Fact]
    public async Task Settings_read_failure_leaves_sms_and_email_enabled()
    {
        await _service.SetPreferencesAsync(UserId, new NotificationPreferenceDto(Sms: true, Email: true, Reminder: true, InApp: true));
        _settings.Throw = true;

        await _service.PublishAsync(new NotificationRequest(UserId, NotificationType.System, "Fallback", "Body"));

        Assert.Equal(1, await _db.Notifications.CountAsync(x => x.UserId == UserId));
        Assert.Equal(1, _sms.Count);
        Assert.Equal(1, _email.Count);
    }

    private sealed class StubSettings : IClinicSettingsService
    {
        public ClinicSettingsDto Current { get; set; } = new("MediCare Clinic", 30, 24, true, true, true, true);
        public bool Throw { get; set; }
        public Task<ClinicSettingsDto> GetAsync(CancellationToken ct = default) =>
            Throw ? Task.FromException<ClinicSettingsDto>(new InvalidOperationException("Settings unavailable")) : Task.FromResult(Current);
        public Task<ServiceResult> SaveAsync(ClinicSettingsDto settings, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class RecordingRealtimeNotifier : IRealtimeNotifier
    {
        public int Count { get; private set; }
        public string? LastLink { get; private set; }
        public Task PushAsync(string userId, string title, string body, CancellationToken ct = default) { Count++; return Task.CompletedTask; }
        public Task PushAsync(string userId, string title, string body, string? link, CancellationToken ct = default)
        {
            Count++;
            LastLink = link;
            return Task.CompletedTask;
        }
    }
    private sealed class RecordingSmsSender : ISmsSender
    {
        public int Count { get; private set; }
        public Task SendAsync(string userId, string message, CancellationToken ct = default) { Count++; return Task.CompletedTask; }
    }
    private sealed class RecordingEmailSender : IEmailSender
    {
        public int Count { get; private set; }
        public bool ShouldThrow { get; set; }
        public Task SendAsync(string userId, string subject, string body, CancellationToken ct = default)
        {
            Count++;
            return ShouldThrow ? Task.FromException(new InvalidOperationException("Expected test failure")) : Task.CompletedTask;
        }
    }
}
