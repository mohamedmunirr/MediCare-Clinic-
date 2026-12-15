using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public record PatientDashboardViewModel(
    PatientProfileDto Profile,
    IReadOnlyList<AppointmentDto> Appointments,
    int UnreadNotifications);

public record DoctorDashboardViewModel(
    DoctorProfileDto Profile,
    string? Email,
    string? Phone,
    string? LicenseNumber,
    IReadOnlyList<AppointmentDto> Appointments,
    ScheduleDto Schedule);

public record AdminDoctorRowViewModel(
    DoctorProfileDto Profile,
    string? Email,
    string? Phone,
    string? LicenseNumber);

public record AdminDashboardViewModel(
    DashboardSummaryDto Summary,
    IReadOnlyList<AdminDoctorRowViewModel> PendingDoctors,
    IReadOnlyList<AdminDoctorRowViewModel> OtherDoctors,
    IReadOnlyList<PatientProfileDto> Patients);
