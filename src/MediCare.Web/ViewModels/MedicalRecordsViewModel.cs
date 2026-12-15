using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

public record MedicalRecordsViewModel(
    int PatientId,
    string PatientName,
    IReadOnlyList<MedicalRecordDto> Records,
    PatientProfileDto? PatientProfile = null
);