using MediCare.Data.Enums;

namespace MediCare.Services.Contracts.Dtos;

// Owner: Mohamed
public record DoctorFilter(string? Name = null, int? SpecializationId = null, string? City = null, DateOnly? Date = null, int Page = 1, int PageSize = 12);
public record DoctorCardDto(int Id, string Name, string Specialty, string City, decimal Fee, DateTime? NextSlotUtc ,string? ImageUrl = null);
public record DoctorDetailsDto(int Id, string Name, string Specialty, string City, string? Hospital, string? Bio,
    decimal Fee, int SlotMinutes, int? YearsExperience, string? ImageUrl, IReadOnlyList<DayHoursDto> Weekly);
public record SlotDto(DateTime StartUtc, DateTime EndUtc, bool Available);

public record BookAppointmentRequest(int DoctorId, int PatientId, DateTime StartUtc, AppointmentType Type = AppointmentType.Consultation, string? Reason = null,
    ConsultationMode Mode = ConsultationMode.InPerson, PaymentMethod PaymentMethod = PaymentMethod.Cash);
public record RescheduleRequest(int AppointmentId, int PatientId, DateTime NewStartUtc);
public record AppointmentDto(int Id, string BookingReference, int DoctorId, string DoctorName, string Specialty,
    int PatientId, string PatientName, DateTime StartUtc, DateTime EndUtc, AppointmentStatus Status,
    AppointmentType Type, string? Reason, decimal Fee, ConsultationMode Mode = ConsultationMode.InPerson);

// The consultation-fee payment attached to one appointment. One row is created with every booking.
public record PaymentDto(int Id, int AppointmentId, decimal Amount, DateTime DueDateUtc, DateTime? PaidAtUtc,
    PaymentMethod Method, PaymentStatus Status, PaymentType Type)
{
    public bool IsPaid => Status == PaymentStatus.Paid;
    public bool CanPayOnline => Status == PaymentStatus.Pending && Method is PaymentMethod.Card or PaymentMethod.Wallet;
}
public record AppointmentFilter(AppointmentStatus? Status = null, DateTime? FromUtc = null, DateTime? ToUtc = null, string? Search = null, int Page = 1, int PageSize = 20);
