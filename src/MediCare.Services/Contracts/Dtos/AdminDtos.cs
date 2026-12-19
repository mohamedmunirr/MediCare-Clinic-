namespace MediCare.Services.Contracts.Dtos;

// Owner: Natalie
public record SpecializationDto(int Id, string Name, int DoctorCount);
public record ClinicSettingsDto(
    string ClinicName,
    int DefaultSlotMinutes,
    int ReminderHours,bool SmsEnabled,bool EmailEnabled,bool ApproveDoctorsManually,bool AllowDarkMode,
    string? HeroImageUrl = null,string? SecondaryImageUrl = null); 

public record DashboardSummaryDto(int Appointments, int ActiveDoctors, int Patients, decimal Revenue, int PendingDoctors);
public record MonthlyPoint(int Month, int Count, decimal Revenue);
public record NamedCount(string Name, int Count);

// Added by Ashraf for the admin reports (Day 5).
public record NamedAmount(string Name, decimal Amount);
public record DemographicsDto(int Patients, IReadOnlyList<NamedCount> Gender, IReadOnlyList<NamedCount> AgeBands);
public record RevenueReportDto(int Year, decimal Paid, decimal Pending, IReadOnlyList<NamedAmount> BySpecialization);

// Admin-only review shape: contact and licence details stay off the public DoctorProfileDto.
public record AdminDoctorDetailDto(DoctorProfileDto Profile, string? Email, string? Phone, string? LicenseNumber);
