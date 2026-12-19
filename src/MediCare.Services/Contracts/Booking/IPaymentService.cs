using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Booking;

// Consultation-fee payments. Booking creates the Pending payment in the same transaction as the appointment;
// this service reads it and lets the patient pay online (Card / Wallet). Cash is collected at the clinic.
public interface IPaymentService
{
    // Patient-scoped: fails with NotAllowed when the appointment belongs to another patient.
    Task<ServiceResult<PaymentDto>> GetForAppointmentAsync(int appointmentId, int patientId, CancellationToken ct = default);

    // Batch lookup for list screens (patient appointments, doctor dashboard, admin appointments).
    Task<IReadOnlyDictionary<int, PaymentDto>> GetForAppointmentsAsync(IEnumerable<int> appointmentIds, CancellationToken ct = default);

    // Simulated online payment: marks a Pending Card/Wallet payment as Paid and stamps PaidAtUtc.
    Task<ServiceResult<PaymentDto>> PayAsync(int appointmentId, int patientId, CancellationToken ct = default);
}
