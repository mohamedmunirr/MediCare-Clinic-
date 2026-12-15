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
}

public class RescheduleInput
{
    [Required] public int AppointmentId { get; set; }
    [Required] public string Start { get; set; } = "";
}

public record AppointmentsViewModel(string Tab, IReadOnlyList<AppointmentDto> Items, DateTime NowUtc);
public record ConfirmationViewModel(AppointmentDto Appointment, string LocalTime);
