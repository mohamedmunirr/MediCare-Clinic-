using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Owner: Ashraf
public record AdminPatientsViewModel(PagedResult<AdminPatientRow> Result, AdminPatientCounts Counts, string? Search, bool? Active)
{
    public PagerModel Pager => new(Result.Page, Result.PageSize, Result.Total);
}

public record AdminAppointmentsViewModel(PagedResult<AppointmentDto> Result, AppointmentStatus? Status, DateOnly? From, DateOnly? To, string? Search,
    IReadOnlyDictionary<int, PaymentDto>? Payments = null)
{
    public PagerModel Pager => new(Result.Page, Result.PageSize, Result.Total);

    public PaymentDto? PaymentFor(int appointmentId) =>
        Payments is not null && Payments.TryGetValue(appointmentId, out var payment) ? payment : null;
}
