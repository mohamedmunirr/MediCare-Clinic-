using MediCare.Services.Contracts.Common;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Accounts;

// Owner: Malak
public interface IAccountService
{
    Task<ServiceResult<string>> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken ct = default);
    Task<ServiceResult<string>> RegisterDoctorAsync(RegisterDoctorRequest request, CancellationToken ct = default);   // creates a Pending DoctorProfile through IDoctorProfileService
    Task<ServiceResult<SignInResultDto>> SignInAsync(SignInRequest request, CancellationToken ct = default);
    Task SignOutAsync(CancellationToken ct = default);
}

public interface IPatientService
{
    Task<ServiceResult<PatientProfileDto>> GetProfileAsync(int patientId, CancellationToken ct = default);
    Task<ServiceResult<PatientProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default);
    Task<ServiceResult> UpdateProfileAsync(int patientId, UpdatePatientProfileRequest request, CancellationToken ct = default);
    Task<ServiceResult> SetAccessAsync(int patientId, bool active, CancellationToken ct = default);   // Natalie calls this
    Task<PagedResult<PatientProfileDto>> SearchAsync(string? query, bool? active, int page = 1, int pageSize = 20, CancellationToken ct = default);
}

// Every feature publishes through this. PublishAsync must never throw.
public interface INotificationService
{
    Task PublishAsync(NotificationRequest request, CancellationToken ct = default);
    Task<PagedResult<NotificationDto>> GetInboxAsync(string userId, NotificationFilter filter, CancellationToken ct = default);
    Task MarkReadAsync(string userId, int notificationId, CancellationToken ct = default);
    Task MarkAllReadAsync(string userId, CancellationToken ct = default);
    Task<int> UnreadCountAsync(string userId, CancellationToken ct = default);
    Task<NotificationPreferenceDto> GetPreferencesAsync(string userId, CancellationToken ct = default);
    Task SetPreferencesAsync(string userId, NotificationPreferenceDto preferences, CancellationToken ct = default);
}

// Defined here by Malak, implemented by the SignalR hub (Mohamed).
public interface IRealtimeNotifier { Task PushAsync(string userId, string title, string body, CancellationToken ct = default); }
public interface ISmsSender { Task SendAsync(string userId, string message, CancellationToken ct = default); }
public interface IEmailSender { Task SendAsync(string userId, string subject, string body, CancellationToken ct = default); }


/// <summary>Creates notification payloads from appointment and prescription events.</summary>
public interface INotificationFactory
{
    NotificationRequest ForAppointment(NotificationType type, AppointmentDto appointment, string recipientUserId);
    NotificationRequest ForPrescription(PrescriptionDto prescription, string recipientUserId);
}
