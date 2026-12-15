using System.ComponentModel.DataAnnotations;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public sealed class PatientProfileEditViewModel
{
    public int Id { get; set; }
    [Required, StringLength(100, MinimumLength = 2)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;
    [Phone]
    [Display(Name = "Phone number (international format)")]
    public string? Phone { get; set; }
    [Display(Name = "Date of birth")]
    public DateOnly? DateOfBirth { get; set; }
    [StringLength(30)]
    [Display(Name = "Gender")]
    public string? Gender { get; set; }
    [Display(Name = "Blood type")]
    public string? BloodType { get; set; }
    [StringLength(500)]
    public string? Allergies { get; set; }
    [StringLength(4000)]
    [Display(Name = "Medical history")]
    public string? MedicalHistory { get; set; }

    /// <summary>Notification preferences shown on My Profile; saved through NotificationsController.Preferences.</summary>
    public NotificationPreferencesEditViewModel Notifications { get; set; } = new();

    public static PatientProfileEditViewModel From(PatientProfileDto profile) => new()
    {
        Id = profile.Id,
        FullName = profile.FullName,
        Phone = profile.Phone,
        DateOfBirth = profile.DateOfBirth,
        Gender = profile.Gender,
        BloodType = profile.BloodType,
        Allergies = profile.Allergies,
        MedicalHistory = profile.MedicalHistory
    };
}
