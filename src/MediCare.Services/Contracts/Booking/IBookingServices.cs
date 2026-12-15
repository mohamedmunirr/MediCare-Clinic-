using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Booking;

// Owner: Mohamed + Natalie
public interface IDoctorDiscoveryService
{
    Task<ServiceResult<PagedResult<DoctorCardDto>>> SearchAsync(DoctorFilter filter, CancellationToken ct = default);   // approved doctors only
    Task<ServiceResult<DoctorDetailsDto>> GetProfileAsync(int doctorId, CancellationToken ct = default);
}

public interface IAvailabilityService
{
    // Range based because FullCalendar asks for a visible period (week/day), not a single date.
    Task<ServiceResult<IReadOnlyList<SlotDto>>> GetSlotsAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    // Single-date overload used by DoctorDiscoveryService and DoctorProfilesController (Natalie).
    Task<IReadOnlyList<SlotDto>> GetSlotsAsync(int doctorId, DateOnly date, CancellationToken ct = default);
    Task<bool> IsSlotFreeAsync(int doctorId, DateTime startUtc, CancellationToken ct = default);
}

// Only this service changes appointment status.
public interface IAppointmentService
{
    Task<ServiceResult<AppointmentDto>> BookAsync(BookAppointmentRequest request, CancellationToken ct = default);
    Task<ServiceResult> CancelAsync(int appointmentId, int patientId, CancellationToken ct = default);
    Task<ServiceResult<AppointmentDto>> RescheduleAsync(RescheduleRequest request, CancellationToken ct = default);
    Task<ServiceResult> ConfirmAsync(int appointmentId, int doctorId, CancellationToken ct = default);
    Task<ServiceResult> RejectAsync(int appointmentId, int doctorId, string? reason, CancellationToken ct = default);
    Task<ServiceResult> CompleteAsync(int appointmentId, CancellationToken ct = default);
    // Must save reason in Appointments.CancelReason. AdminAppointmentService (Ashraf) sends the notifications, so do not notify here.
    Task<ServiceResult> AdminCancelAsync(int appointmentId, string? reason, CancellationToken ct = default);
    Task<ServiceResult<AppointmentDto>> GetByIdAsync(int appointmentId, CancellationToken ct = default);
    Task<IReadOnlyList<AppointmentDto>> GetForPatientAsync(int patientId, AppointmentStatus? status = null, CancellationToken ct = default);
    Task<IReadOnlyList<AppointmentDto>> GetForDoctorAsync(int doctorId, DateTime? fromUtc = null, DateTime? toUtc = null, AppointmentStatus? status = null, CancellationToken ct = default);
    Task<PagedResult<AppointmentDto>> GetAllAsync(AppointmentFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<AppointmentDto>> GetUpcomingAsync(TimeSpan window, CancellationToken ct = default);   // not yet reminded
    Task<ServiceResult> MarkReminderSentAsync(int appointmentId, CancellationToken ct = default);
    Task<bool> HasRelationshipAsync(int doctorId, int patientId, CancellationToken ct = default);
}
