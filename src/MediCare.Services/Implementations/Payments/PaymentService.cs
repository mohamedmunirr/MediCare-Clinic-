using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Services.Implementations.Payments;

// Real IPaymentService. There is no live payment gateway in this release: PayAsync is a simulated checkout
// that follows the same rules as FakePaymentService (Card/Wallet only, Pending only, patient must own the visit).
public class PaymentService : IPaymentService
{
    private const string AlreadyPaid = "This appointment is already paid.";
    private const string CannotPayNow = "This payment can no longer be paid.";
    private const string CashAtClinic = "This appointment is set to be paid in cash at the clinic.";
    private const string VisitClosed = "This appointment can no longer be paid.";

    private readonly ApplicationDbContext _db;
    private readonly IClinicClock _clock;

    public PaymentService(ApplicationDbContext db, IClinicClock clock)
    {
        _db = db;
        _clock = clock;
    }

    private static PaymentDto Map(Payment p) => new(p.Id, p.AppointmentId, p.Amount, p.DueDateUtc, p.PaidAtUtc, p.Method, p.Status, p.Type);

    private IQueryable<Payment> FeePayments(int appointmentId) =>
        _db.Payments.Where(p => p.AppointmentId == appointmentId && p.Type == PaymentType.ConsultationFee);

    public async Task<ServiceResult<PaymentDto>> GetForAppointmentAsync(int appointmentId, int patientId, CancellationToken ct = default)
    {
        var appointment = await _db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        if (appointment is null) return ServiceResult<PaymentDto>.Fail(ErrorCodes.NotFound);
        if (appointment.PatientId != patientId) return ServiceResult<PaymentDto>.Fail(ErrorCodes.NotAllowed);

        var payment = await FeePayments(appointmentId).AsNoTracking().OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
        return payment is null ? ServiceResult<PaymentDto>.Fail(ErrorCodes.NotFound) : ServiceResult<PaymentDto>.Ok(Map(payment));
    }

    public async Task<IReadOnlyDictionary<int, PaymentDto>> GetForAppointmentsAsync(IEnumerable<int> appointmentIds, CancellationToken ct = default)
    {
        var ids = appointmentIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, PaymentDto>();

        var rows = await _db.Payments.AsNoTracking()
            .Where(p => ids.Contains(p.AppointmentId) && p.Type == PaymentType.ConsultationFee)
            .OrderBy(p => p.Id)
            .ToListAsync(ct);
        return rows.GroupBy(p => p.AppointmentId).ToDictionary(g => g.Key, g => Map(g.Last()));
    }

    public async Task<ServiceResult<PaymentDto>> PayAsync(int appointmentId, int patientId, CancellationToken ct = default)
    {
        var appointment = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        if (appointment is null) return ServiceResult<PaymentDto>.Fail(ErrorCodes.NotFound);
        if (appointment.PatientId != patientId) return ServiceResult<PaymentDto>.Fail(ErrorCodes.NotAllowed);
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
            return ServiceResult<PaymentDto>.Fail(ErrorCodes.InvalidState, VisitClosed);

        var payment = await FeePayments(appointmentId).OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
        if (payment is null) return ServiceResult<PaymentDto>.Fail(ErrorCodes.NotFound);
        if (payment.Status == PaymentStatus.Paid) return ServiceResult<PaymentDto>.Fail(ErrorCodes.InvalidState, AlreadyPaid);
        if (payment.Status != PaymentStatus.Pending) return ServiceResult<PaymentDto>.Fail(ErrorCodes.InvalidState, CannotPayNow);
        if (payment.Method == PaymentMethod.Cash) return ServiceResult<PaymentDto>.Fail(ErrorCodes.Invalid, CashAtClinic);

        payment.Status = PaymentStatus.Paid;
        payment.PaidAtUtc = _clock.UtcNow;
        await _db.SaveChangesAsync(ct);
        return ServiceResult<PaymentDto>.Ok(Map(payment));
    }
}
