using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Error is set when the search could not run (the page then shows its error state with the filters still usable).
public record DoctorListViewModel(DoctorFilter Filter, PagedResult<DoctorCardDto> Doctors, IReadOnlyList<SpecializationDto> Specializations, string? Error = null)
{
    public bool HasFilters => !string.IsNullOrWhiteSpace(Filter.Name) || Filter.SpecializationId is not null
        || !string.IsNullOrWhiteSpace(Filter.City) || Filter.Date is not null;
}
