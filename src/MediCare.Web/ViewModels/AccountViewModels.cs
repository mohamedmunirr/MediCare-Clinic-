using System.ComponentModel.DataAnnotations;

namespace MediCare.Web.ViewModels;

public class LoginViewModel
{
    [Required, EmailAddress]
    [Display(Name = "Email address")]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class SignUpViewModel
{
    [Required, StringLength(100, MinimumLength = 2)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = "";

    [Required, EmailAddress]
    [Display(Name = "Email address")]
    public string Email { get; set; } = "";

    [Required, Phone]
    [Display(Name = "Phone number")]
    public string Phone { get; set; } = "";

    [Required, MinLength(8), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, Compare(nameof(Password)), DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";

    [Required]
    public string AccountType { get; set; } = "Patient";

    [Display(Name = "Date of birth")]
    public DateOnly? DateOfBirth { get; set; }

    [StringLength(30)]
    [Display(Name = "Gender")]
    public string? Gender { get; set; }

    [Display(Name = "Blood type")]
    public string? BloodType { get; set; }

    public string? Allergies { get; set; }

    [Display(Name = "Specialization")]
    public int? SpecializationId { get; set; }

    public string? City { get; set; }

    [Display(Name = "Consultation fee (EGP)")]
    public decimal? Fee { get; set; }

    [Display(Name = "Medical license number")]
    public string? LicenseNumber { get; set; }
}

public record PendingRegistrationViewModel(string FullName, string Email);
