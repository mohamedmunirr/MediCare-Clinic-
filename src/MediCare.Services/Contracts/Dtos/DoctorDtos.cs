using MediCare.Data.Enums;

namespace MediCare.Services.Contracts.Dtos;

// Owner: Leqaa
public record DoctorProfileDto(
    int Id, string UserId, string FullName, int SpecializationId, string Specialty, string City,string? Hospital, string? Bio,
    decimal Fee, int SlotMinutes, DoctorStatus Status, int? YearsExperience, string? ImageUrl = null);
public record CreateDoctorProfileRequest(string UserId, string FullName, int SpecializationId, string City, decimal Fee, string? Hospital = null, string? Bio = null, string? LicenseNumber = null);
public record UpdateDoctorProfileRequest(string City, string? Hospital, string? Bio,
    decimal Fee, int? YearsExperience, string? ProfileImagePath = null);

public record DayHoursDto(DayOfWeek Day, TimeSpan From, TimeSpan To, bool IsOff);
public record VacationDto(int Id, DateOnly From, DateOnly To);
// Agreed shape between Leqaa (provider) and Mohamed (slot calculation).
public record ScheduleDto(int DoctorId, int SlotMinutes, IReadOnlyList<DayHoursDto> Weekly, IReadOnlyList<VacationDto> Vacations);

public record DocumentDto(int Id, string FileName, string ContentType, long SizeBytes);
public record DocumentContentDto(Stream Content, string FileName, string ContentType);
public record CreateMedicalRecordRequest(int AppointmentId, string? Symptoms, string Diagnosis, string? TreatmentNotes);
public record MedicalRecordDto(int Id, int AppointmentId, int DoctorId, int PatientId, string? Symptoms, string Diagnosis,
    string? TreatmentNotes, DateTime CreatedAtUtc, IReadOnlyList<DocumentDto> Documents);

public record PrescriptionItemDto(string Medication, string Dosage, string Frequency, int DurationDays);
// MedicalRecordId is optional: pass a record id to issue a visit-linked prescription, or omit it and pass
// PatientId to issue a direct prescription without a visit record.
public record CreatePrescriptionRequest(int? MedicalRecordId, string? Notes, int ValidDays, IReadOnlyList<PrescriptionItemDto> Items,
    int? PatientId = null, string? Diagnosis = null);
public record PrescriptionDto(int Id, string Number, int? MedicalRecordId, DateTime IssuedAtUtc, int ValidDays, string? Notes,
    string DoctorName, string PatientName, string Diagnosis, IReadOnlyList<PrescriptionItemDto> Items,
    int? PatientId = null, int? DoctorId = null);
