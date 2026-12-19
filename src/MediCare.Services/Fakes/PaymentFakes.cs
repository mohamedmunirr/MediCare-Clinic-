using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Fakes;

// In-memory IPaymentService over FakeStore.Payments. Same rules as the real PaymentService.
public class FakePaymentService : FakeBase, IPaymentService
{
    private readonly FakeStore _s;
    public FakePaymentService(FakeStore s) => _s = s;

    public Task<ServiceResult<PaymentDto>> GetForAppointmentAsync(int appointmentId, int patientId, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var appointment = _s.Appointments.FirstOrDefault(a => a.Id == appointmentId);
            if (appointment is null) return Fail<PaymentDto>(ErrorCodes.NotFound);
            if (appointment.PatientId != patientId) return Fail<PaymentDto>(ErrorCodes.NotAllowed);
            var payment = _s.Payments.Where(p => p.AppointmentId == appointmentId && p.Type == PaymentType.ConsultationFee)
                .OrderByDescending(p => p.Id).FirstOrDefault();
            return payment is null ? Fail<PaymentDto>(ErrorCodes.NotFound) : Ok(payment);
        }
    }

    public Task<IReadOnlyDictionary<int, PaymentDto>> GetForAppointmentsAsync(IEnumerable<int> appointmentIds, CancellationToken ct = default)
    {
        var ids = appointmentIds.ToHashSet();
        lock (_s.Lock)
        {
            var map = _s.Payments
                .Where(p => ids.Contains(p.AppointmentId) && p.Type == PaymentType.ConsultationFee)
                .GroupBy(p => p.AppointmentId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Id).First());
            return Task.FromResult<IReadOnlyDictionary<int, PaymentDto>>(map);
        }
    }

    public Task<ServiceResult<PaymentDto>> PayAsync(int appointmentId, int patientId, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var appointment = _s.Appointments.FirstOrDefault(a => a.Id == appointmentId);
            if (appointment is null) return Fail<PaymentDto>(ErrorCodes.NotFound);
            if (appointment.PatientId != patientId) return Fail<PaymentDto>(ErrorCodes.NotAllowed);
            if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
                return Fail<PaymentDto>(ErrorCodes.InvalidState, "This appointment can no longer be paid.");

            var index = _s.Payments.FindIndex(p => p.AppointmentId == appointmentId && p.Type == PaymentType.ConsultationFee);
            if (index < 0) return Fail<PaymentDto>(ErrorCodes.NotFound);
            var payment = _s.Payments[index];
            if (payment.Status == PaymentStatus.Paid) return Fail<PaymentDto>(ErrorCodes.InvalidState, "This appointment is already paid.");
            if (payment.Status != PaymentStatus.Pending) return Fail<PaymentDto>(ErrorCodes.InvalidState, "This payment can no longer be paid.");
            if (payment.Method == PaymentMethod.Cash) return Fail<PaymentDto>(ErrorCodes.Invalid, "This appointment is set to be paid in cash at the clinic.");

            var paid = payment with { Status = PaymentStatus.Paid, PaidAtUtc = DateTime.UtcNow };
            _s.Payments[index] = paid;
            return Ok(paid);
        }
    }
}
