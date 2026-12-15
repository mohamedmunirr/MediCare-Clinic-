using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Owner: Ashraf
public record AdminOverviewViewModel(int Year, IReadOnlyList<int> Years, bool IsCurrentYear, int ThisMonthAppointments,
    DashboardSummaryDto Summary, IReadOnlyList<DoctorProfileDto> PendingDoctors);
