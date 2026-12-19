using System.ComponentModel.DataAnnotations;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public record BookViewModel(DoctorDetailsDto Doctor, string SlotsUrl, int? RescheduleId, string? PrefillStartUtc = null, string? PrefillWhen = null);

public class BookInput
{
    [Required] public int DoctorId { get; set; }
    [Required] public string Start { get; set; } = "";          // ISO UTC value from the calendar
    public AppointmentType Type { get; set; } = AppointmentType.Consultation;
    [StringLength(500)] public string? Reason { get; set; }
    public ConsultationMode Mode { get; set; } = ConsultationMode.InPerson;          // in-clinic (offline) or online video
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;           // Cash at clinic, or Card/Wallet via demo checkout
}

public class RescheduleInput
{
    [Required] public int AppointmentId { get; set; }
    [Required] public string Start { get; set; } = "";
}

public record AppointmentsViewModel(string Tab, IReadOnlyList<AppointmentDto> Items, DateTime NowUtc,
    IReadOnlyDictionary<int, PaymentDto>? Payments = null)
{
    public PaymentDto? PaymentFor(int appointmentId) =>
        Payments is not null && Payments.TryGetValue(appointmentId, out var payment) ? payment : null;
}

public record ConfirmationViewModel(AppointmentDto Appointment, string LocalTime, PaymentDto? Payment = null);
