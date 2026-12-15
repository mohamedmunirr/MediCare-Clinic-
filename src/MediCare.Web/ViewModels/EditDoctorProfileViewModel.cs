using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace MediCare.Web.ViewModels;

public class EditDoctorProfileViewModel
{
    [Required(ErrorMessage = "City is required")]
    public string City { get; set; } = string.Empty;

    public string? Hospital { get; set; }

    public string? Bio { get; set; }

    [Range(0, 100000, ErrorMessage = "Enter a valid consultation fee")]
    public decimal Fee { get; set; }

    [Range(0, 80, ErrorMessage = "Enter valid years of experience")]
    public int? YearsExperience { get; set; }

    public string? CurrentImageUrl { get; set; }

    public IFormFile? ProfileImage { get; set; }
}