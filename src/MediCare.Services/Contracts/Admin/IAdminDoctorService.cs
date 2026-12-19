using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Admin;

// Owner: Ashraf (admin side). Admin doctor management on top of IDoctorProfileService and INotificationService.
public enum DoctorAdminAction { Approve, Reject, Suspend, Reinstate }

public interface IAdminDoctorService
{
    Task<IReadOnlyList<DoctorProfileDto>> ListAsync(DoctorStatus? status, string? search, CancellationToken ct = default);
    Task<ServiceResult<AdminDoctorDetailDto>> GetAsync(int doctorId, CancellationToken ct = default);

    // Checks the transition, saves the new status and notifies the doctor. adminUserId is only logged.
    Task<ServiceResult<DoctorStatus>> ApplyAsync(int doctorId, DoctorAdminAction action, string? adminUserId, CancellationToken ct = default);
}
