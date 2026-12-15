using MediCare.Data.Enums;

namespace MediCare.Services.Contracts.Dtos;

// Owner: Malak
public record RegisterPatientRequest(string FullName, string Email, string Phone, string Password, DateOnly? DateOfBirth = null, string? BloodType = null, string? Allergies = null)
{
    public string? Gender { get; init; }
}
public record RegisterDoctorRequest(string FullName, string Email, string Phone, string Password, int SpecializationId, string City, decimal Fee, string? LicenseNumber = null);
public record SignInRequest(string Email, string Password, bool RememberMe = false);
public record SignInResultDto(string UserId, string Role, string RedirectPath);

public record PatientProfileDto(int Id, string UserId, string FullName, string Email, string? Phone, DateOnly? DateOfBirth,
    string? BloodType, string? Allergies, string? MedicalHistory, bool IsActive)
{
    public string? Gender { get; init; }
}
public record UpdatePatientProfileRequest(string FullName, string? Phone, DateOnly? DateOfBirth, string? BloodType, string? Allergies, string? MedicalHistory)
{
    public string? Gender { get; init; }
}

public record NotificationRequest(string UserId, NotificationType Type, string Title, string Body, string? Link = null);
public record NotificationDto(int Id, NotificationType Type, string Title, string Body, string? Link, bool IsRead, DateTime CreatedAtUtc);
public record NotificationFilter(NotificationType? Type = null, bool? UnreadOnly = null, int Page = 1, int PageSize = 20);
public record NotificationPreferenceDto(bool Sms, bool Email, bool Reminder, bool InApp);
