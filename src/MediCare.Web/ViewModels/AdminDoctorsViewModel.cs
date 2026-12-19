using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Owner: Ashraf
public record AdminDoctorsViewModel(
    IReadOnlyList<DoctorProfileDto> Doctors,
    DoctorStatus? Status,
    string? Search,
    AdminDoctorDetailDto? Selected,
    IReadOnlyList<DoctorAdminAction> SelectedActions);
