using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public record DoctorDashboardViewModel(
    DoctorProfileDto Profile,
    string Greeting,
    string DoctorSurname,
    string DateLabel,
    string TodayLabel,
    string SpecialtyCity,
    int PendingRequestCount,
    int TotalPatientCount,
    int AvgVisitMinutes,
    int VisitsThisWeek,
    DoctorDashboardUpNextViewModel? UpNext,
    IReadOnlyList<DoctorDashboardScheduleItemViewModel> TodaySchedule,
    IReadOnlyList<DoctorDashboardRequestViewModel> PendingRequests,
    IReadOnlyList<DoctorDashboardDayViewModel> VisitsByDay,
    IReadOnlyDictionary<int, PaymentDto>? Payments = null)
{
    public PaymentDto? PaymentFor(int appointmentId) =>
        Payments is not null && Payments.TryGetValue(appointmentId, out var payment) ? payment : null;
}

public record DoctorDashboardUpNextViewModel(
    int AppointmentId,
    int PatientId,
    string PatientName,
    string Initials,
    string Subtitle,
    string BloodType,
    string Allergy,
    string Phone,
    string TimeLabel,
    string WhenLabel,
    string ModeLabel,
    bool IsOnline,
    bool CanJoin,
    bool CanStart,
    string Reason,
    string LastVisitLabel);

public record DoctorDashboardScheduleItemViewModel(
    int AppointmentId,
    string TimeRange,
    string PatientName,
    string Details,
    bool IsNow,
    bool IsOnline,
    bool CanJoin);

public record DoctorDashboardRequestViewModel(
    int AppointmentId,
    string PatientName,
    string Initials,
    string Details,
    bool IsOnline,
    bool CanJoin);

public record DoctorDashboardDayViewModel(
    string Label,
    int Count,
    bool IsToday,
    bool IsOff,
    string HeightPercent);
