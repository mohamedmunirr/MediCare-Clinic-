using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public sealed class NotificationPreferencesEditViewModel
{
    public bool InApp { get; set; } = true;
    public bool Email { get; set; } = true;
    public bool Sms { get; set; } = true;
    public bool Reminder { get; set; } = true;
    /// <summary>Local URL to return to after saving (used when the form is embedded in My Profile).</summary>
    public string? ReturnUrl { get; set; }

    public static NotificationPreferencesEditViewModel From(NotificationPreferenceDto preferences) => new()
    {
        InApp = preferences.InApp,
        Email = preferences.Email,
        Sms = preferences.Sms,
        Reminder = preferences.Reminder
    };
}
