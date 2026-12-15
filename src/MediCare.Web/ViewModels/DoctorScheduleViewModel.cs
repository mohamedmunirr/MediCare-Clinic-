using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public record DoctorScheduleViewModel(
    ScheduleDto Schedule,
    IReadOnlyList<AppointmentDto> Appointments,
    DateTime WeekStart,
    DateTime WeekEnd
);