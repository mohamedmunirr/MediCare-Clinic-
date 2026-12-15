using MediCare.Services.Contracts.Dtos;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace MediCare.Web.ViewModels;

// Owner: Ashraf
public record AdminSettingsViewModel(IReadOnlyList<SpecializationDto> Specializations, ClinicSettingsForm Settings);

// Form binding for ClinicSettingsDto (checkboxes post nothing when unticked, so bools default to false).
public class ClinicSettingsForm
{
    public string ClinicName { get; set; } = "";
    public int DefaultSlotMinutes { get; set; } = 30;
    public int ReminderHours { get; set; } = 24;
    public bool SmsEnabled { get; set; }
    public bool EmailEnabled { get; set; }
    public bool ApproveDoctorsManually { get; set; }
    public bool AllowDarkMode { get; set; }

    public string? HeroImageUrl { get; set; }
    public string? SecondaryImageUrl { get; set; }
    [JsonIgnore] public IFormFile? HeroImageFile { get; set; }
    [JsonIgnore] public IFormFile? SecondaryImageFile { get; set; }

    public static ClinicSettingsForm From(ClinicSettingsDto d) => new()
    {
        ClinicName = d.ClinicName,
        DefaultSlotMinutes = d.DefaultSlotMinutes,
        ReminderHours = d.ReminderHours,
        SmsEnabled = d.SmsEnabled,
        EmailEnabled = d.EmailEnabled,
        ApproveDoctorsManually = d.ApproveDoctorsManually,
        AllowDarkMode = d.AllowDarkMode,
        HeroImageUrl = d.HeroImageUrl,
        SecondaryImageUrl = d.SecondaryImageUrl
    };

    public ClinicSettingsDto ToDto() =>
        new(ClinicName ?? "", DefaultSlotMinutes, ReminderHours, SmsEnabled, EmailEnabled,
            ApproveDoctorsManually, AllowDarkMode, HeroImageUrl, SecondaryImageUrl);
}