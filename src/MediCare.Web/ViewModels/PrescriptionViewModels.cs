using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Owner: Natalie. Patient-facing prescription history and printable HTML prescription views (Day 6).
public record PrescriptionHistoryViewModel(
    string PatientName,
    IReadOnlyList<PrescriptionDto> Prescriptions,
    string? Error = null)
{
    public static PrescriptionHistoryViewModel Failed(string error) =>
        new("", Array.Empty<PrescriptionDto>(), error);
}

public record PrescriptionPrintViewModel(
    PrescriptionDto? Prescription,
    IReadOnlyList<PrescriptionDto> History,
    string? ErrorTitle = null,
    string? ErrorMessage = null)
{
    public static PrescriptionPrintViewModel Failed(string title, string message) =>
        new(null, Array.Empty<PrescriptionDto>(), title, message);
}
