using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Admin;

// Owner: Ashraf (admin side). Built on IPatientService and IAppointmentService.
public record AdminPatientRow(PatientProfileDto Patient, int Visits);
public record AdminPatientCounts(int Registered, int Active, int Suspended);

public interface IAdminPatientService
{
    Task<PagedResult<AdminPatientRow>> SearchAsync(string? query, bool? active, int page, int pageSize, CancellationToken ct = default);
    Task<AdminPatientCounts> CountsAsync(CancellationToken ct = default);
    Task<ServiceResult> SetAccessAsync(int patientId, bool active, string? adminUserId, CancellationToken ct = default);
}

public interface IAdminAppointmentService
{
    Task<PagedResult<AppointmentDto>> ListAsync(AppointmentFilter filter, CancellationToken ct = default);

    // Cancels a Pending or Confirmed appointment, keeps the reason, and notifies the patient and the doctor.
    Task<ServiceResult> CancelAsync(int appointmentId, string reason, string? adminUserId, CancellationToken ct = default);
}
