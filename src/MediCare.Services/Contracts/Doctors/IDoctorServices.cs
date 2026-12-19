using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Doctors;

// Owner: Leqaa
public interface IDoctorProfileService
{
    Task<ServiceResult<int>> CreatePendingAsync(CreateDoctorProfileRequest request, CancellationToken ct = default);
    Task<ServiceResult> SetStatusAsync(int doctorId, DoctorStatus status, CancellationToken ct = default);   // Natalie calls this
    Task<bool> IsApprovedAsync(string userId, CancellationToken ct = default);                              // Malak calls this at login
    Task<ServiceResult<DoctorProfileDto>> GetAsync(int doctorId, CancellationToken ct = default);
    Task<ServiceResult<AdminDoctorDetailDto>> GetForAdminAsync(int doctorId, CancellationToken ct = default);
    Task<ServiceResult<DoctorProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default);
    Task<ServiceResult> UpdateAsync(int doctorId, UpdateDoctorProfileRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DoctorProfileDto>> ListForAdminAsync(DoctorStatus? status = null, string? search = null, CancellationToken ct = default);
}

public interface IWorkingHoursService
{
    Task<ScheduleDto> GetScheduleAsync(int doctorId, CancellationToken ct = default);
    Task<ServiceResult> SaveWeeklyAsync(int doctorId, int slotMinutes, IReadOnlyList<DayHoursDto> weekly, CancellationToken ct = default);
    Task<ServiceResult<int>> AddVacationAsync(int doctorId, DateOnly from, DateOnly to, CancellationToken ct = default);
    Task<ServiceResult> RemoveVacationAsync(int doctorId, int vacationId, CancellationToken ct = default);
}

public interface IMedicalRecordService
{
    Task<ServiceResult<MedicalRecordDto>> CreateAsync(int doctorId, CreateMedicalRecordRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<MedicalRecordDto>> GetByPatientAsync(int patientId, CancellationToken ct = default);   // read access for the patient portal
    Task<ServiceResult<IReadOnlyList<MedicalRecordDto>>> GetForDoctorAsync(int doctorId, int patientId, CancellationToken ct = default);
    Task<ServiceResult<DocumentDto>> AddDocumentAsync(int doctorId, int recordId, string fileName, string contentType, Stream content, CancellationToken ct = default);
    Task<ServiceResult<DocumentContentDto>> GetDocumentAsync(int documentId, CancellationToken ct = default);
}

public interface IPrescriptionService
{
    Task<ServiceResult<PrescriptionDto>> CreateAsync(int doctorId, CreatePrescriptionRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<PrescriptionDto>> GetForPatientAsync(int patientId, CancellationToken ct = default);
    Task<ServiceResult<PrescriptionDto>> GetPrintDataAsync(int prescriptionId, CancellationToken ct = default);
}

public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string key, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
}
