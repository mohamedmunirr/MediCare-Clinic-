using MediCare.Data.Enums;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Owner: Natalie. Read-only My Care patient portal (Day 4: appointments; Day 5: medical records, prescriptions & documents).
public record MyCareDocumentItemViewModel(
    int Id,
    int RecordId,
    string FileName,
    string ContentType,
    long SizeBytes,
    string RecordDiagnosis,
    string DoctorLabel,
    DateTime CreatedAtUtc);

public record MyCareIndexViewModel(
    string PatientName,
    IReadOnlyList<AppointmentDto> Upcoming,
    IReadOnlyList<AppointmentDto> Past,
    int UpcomingCount,
    int PastCount,
    int PendingCount,
    int CompletedCount,
    string Scope,
    AppointmentStatus? StatusFilter,
    string? Error = null)
{
    public IReadOnlyList<MedicalRecordDto> MedicalRecords { get; init; } = Array.Empty<MedicalRecordDto>();
    public IReadOnlyList<PrescriptionDto> Prescriptions { get; init; } = Array.Empty<PrescriptionDto>();
    public IReadOnlyList<MyCareDocumentItemViewModel> Documents { get; init; } = Array.Empty<MyCareDocumentItemViewModel>();
    public IReadOnlyDictionary<int, string> DoctorNames { get; init; } = new Dictionary<int, string>();
    public string? RecordsError { get; init; }
    public string? PrescriptionsError { get; init; }

    public bool HasFilters => !string.Equals(Scope, "all", StringComparison.OrdinalIgnoreCase) || StatusFilter is not null;
    public bool ShowUpcoming => !string.Equals(Scope, "past", StringComparison.OrdinalIgnoreCase);
    public bool ShowPast => !string.Equals(Scope, "upcoming", StringComparison.OrdinalIgnoreCase);

    public static MyCareIndexViewModel Failed(string error, string scope = "all", AppointmentStatus? status = null) =>
        new("", Array.Empty<AppointmentDto>(), Array.Empty<AppointmentDto>(), 0, 0, 0, 0, scope, status, error);
}
