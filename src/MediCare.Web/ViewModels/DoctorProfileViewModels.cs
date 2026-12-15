using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Owner: Natalie. Public doctor profile page with weekly hours and upcoming open dates.
public record AvailableDateViewModel(DateOnly Date, IReadOnlyList<DateTime> OpenSlotsUtc);

public record DoctorProfilePageViewModel(
    DoctorDetailsDto? Doctor,
    IReadOnlyList<AvailableDateViewModel> AvailableDates,
    string? AvailabilityError = null,
    string? ErrorTitle = null,
    string? ErrorMessage = null)
{
    public static DoctorProfilePageViewModel Failed(string title, string message) =>
        new(null, Array.Empty<AvailableDateViewModel>(), null, title, message);
}
