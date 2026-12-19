using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Implementations.Booking;

// Owner: Mohamed. The only service that changes appointment status.
// Double booking is prevented twice: an availability check, and the unique index on (DoctorId, StartUtc) for active statuses.
public class AppointmentService : IAppointmentService
{
    private readonly ApplicationDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IAvailabilityService _availability;
    private readonly IWorkingHoursService _hours;
    private readonly IAppointmentFactory _factory;
    private readonly INotificationService _notifications;
    private readonly INotificationFactory _notificationFactory;
    private readonly IClinicClock _clock;
    private readonly ILogger<AppointmentService> _log;

    public AppointmentService(ApplicationDbContext db, IUnitOfWork uow, IAvailabilityService availability, IWorkingHoursService hours,
        IAppointmentFactory factory, INotificationService notifications, INotificationFactory notificationFactory,
        IClinicClock clock, ILogger<AppointmentService> log)
    {
        _db = db; _uow = uow; _availability = availability; _hours = hours; _factory = factory;
        _notifications = notifications; _notificationFactory = notificationFactory; _clock = clock; _log = log;
    }

    // ---------- helpers ----------
    private IQueryable<Appointment> Full() => _db.Appointments.AsNoTracking()
        .Include(a => a.Doctor).ThenInclude(d => d.User)
        .Include(a => a.Doctor).ThenInclude(d => d.DoctorSpecializations).ThenInclude(x => x.Specialization)
        .Include(a => a.Patient).ThenInclude(p => p.User);

    private static AppointmentDto Map(Appointment a) => new(
        a.Id, a.BookingReference, a.DoctorId, a.Doctor.User.FullName,
        a.Doctor.DoctorSpecializations.OrderByDescending(x => x.IsPrimary).Select(x => x.Specialization.Name).FirstOrDefault() ?? "",
        a.PatientId, a.Patient.User.FullName, a.StartUtc, a.EndUtc, a.Status, a.Type, a.Reason, a.Fee, a.Mode);

    private static DateTime AsUtc(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : DateTime.SpecifyKind(d, DateTimeKind.Utc);

    private Task<Appointment?> LoadFullAsync(int id, CancellationToken ct) => Full().FirstOrDefaultAsync(a => a.Id == id, ct);

    // Why is this slot not bookable? Null means it is free.
    private async Task<string?> CheckSlotAsync(int doctorId, DateTime startUtc, CancellationToken ct)
    {
        var res = await _availability.GetSlotsAsync(doctorId, startUtc, startUtc.AddMinutes(1), ct);
        var slot = res.Data?.FirstOrDefault(s => s.StartUtc == startUtc);
        if (slot is not null) return slot.Available ? null : ErrorCodes.SlotTaken;
        var schedule = await _hours.GetScheduleAsync(doctorId, ct);
        var date = _clock.ClinicDate(startUtc);
        return schedule.Vacations.Any(v => date >= v.From && date <= v.To) ? ErrorCodes.DoctorOnVacation : ErrorCodes.OutsideWorkingHours;
    }

    // Notifications are sent after the data is saved, and never break the main operation.
    private async Task NotifyAsync(NotificationType type, Appointment full, params string[] recipientUserIds)
    {
        try
        {
            var dto = Map(full);
            foreach (var userId in recipientUserIds)
                await _notifications.PublishAsync(_notificationFactory.ForAppointment(type, dto, userId));
        }
        catch (Exception ex) { _log.LogError(ex, "Notification after appointment change failed"); }
    }

    private static bool CanMove(AppointmentStatus from, AppointmentStatus to) => to switch
    {
        AppointmentStatus.Confirmed => from == AppointmentStatus.Pending,
        AppointmentStatus.Rejected => from == AppointmentStatus.Pending,
        AppointmentStatus.Cancelled => from is AppointmentStatus.Pending or AppointmentStatus.Confirmed,
        AppointmentStatus.Completed => from == AppointmentStatus.Confirmed,
        _ => false
    };

    // Keeps the consultation-fee payment in step with the visit, saved in the same transaction as the status change:
    // completing a visit collects a Pending payment (cash at reception or an online payment not paid yet);
    // cancelling/rejecting a visit refunds a payment that was already paid online.
    private async Task SyncPaymentAsync(int appointmentId, AppointmentStatus to, CancellationToken ct)
    {
        if (to is not (AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.Rejected)) return;
        var payments = await _db.Payments
            .Where(p => p.AppointmentId == appointmentId && p.Type == PaymentType.ConsultationFee)
            .ToListAsync(ct);
        foreach (var p in payments)
        {
            if (to == AppointmentStatus.Completed && p.Status == PaymentStatus.Pending)
            {
                p.Status = PaymentStatus.Paid;
                p.PaidAtUtc = _clock.UtcNow;
            }
            else if (to is AppointmentStatus.Cancelled or AppointmentStatus.Rejected && p.Status == PaymentStatus.Paid)
            {
                p.Status = PaymentStatus.Refunded;
            }
        }
    }

    private async Task<ServiceResult> TransitionAsync(int id, Func<Appointment, bool> isAllowed, AppointmentStatus to, string? reason,
        NotificationType? notify, bool toPatient, bool toDoctor, CancellationToken ct)
    {
        var a = await _uow.Appointments.Query(true).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ServiceResult.Fail(ErrorCodes.NotFound);
        if (!isAllowed(a)) return ServiceResult.Fail(ErrorCodes.NotAllowed);
        if (!CanMove(a.Status, to)) return ServiceResult.Fail(ErrorCodes.InvalidState, "This appointment can no longer be changed.");

        a.Status = to;
        if (!string.IsNullOrWhiteSpace(reason)) a.CancelReason = reason.Trim();
        await SyncPaymentAsync(a.Id, to, ct);
        await _uow.CompleteAsync(ct);

        if (notify is NotificationType type)
        {
            var full = await LoadFullAsync(id, ct);
            if (full is not null)
            {
                var recipients = new List<string>();
                if (toPatient) recipients.Add(full.Patient.UserId);
                if (toDoctor) recipients.Add(full.Doctor.UserId);
                await NotifyAsync(type, full, recipients.ToArray());
            }
        }
        return ServiceResult.Ok();
    }

    // ---------- booking ----------
    public async Task<ServiceResult<AppointmentDto>> BookAsync(BookAppointmentRequest r, CancellationToken ct = default)
    {
        var start = AsUtc(r.StartUtc);
        if (start <= _clock.UtcNow) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.Invalid, "Choose a future time.");
        if (!Enum.IsDefined(r.Mode) || !Enum.IsDefined(r.PaymentMethod))
            return ServiceResult<AppointmentDto>.Fail(ErrorCodes.Invalid, "Choose a valid consultation type and payment method.");

        var doctor = await _uow.Doctors.Query().FirstOrDefaultAsync(d => d.Id == r.DoctorId && d.Status == DoctorStatus.Approved, ct);
        var patient = await _uow.Patients.Query().FirstOrDefaultAsync(p => p.Id == r.PatientId, ct);
        if (doctor is null || patient is null) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound);
        if (!patient.IsActive) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotAllowed);

        var problem = await CheckSlotAsync(doctor.Id, start, ct);
        if (problem is not null) return ServiceResult<AppointmentDto>.Fail(problem);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var appointment = _factory.Create(r with { StartUtc = start }, doctor);
        await _uow.Appointments.AddAsync(appointment, ct);
        // The consultation-fee payment is part of the same transaction as the appointment.
        _db.Payments.Add(new Payment
        {
            Appointment = appointment,
            Amount = appointment.Fee,
            DueDateUtc = appointment.StartUtc,
            Method = r.PaymentMethod,
            Status = PaymentStatus.Pending,
            Type = PaymentType.ConsultationFee
        });
        try
        {
            await _uow.CompleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            return ServiceResult<AppointmentDto>.Fail(ErrorCodes.SlotTaken);   // someone else got the slot first
        }

        var full = await LoadFullAsync(appointment.Id, ct);
        if (full is null) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound);
        await NotifyAsync(NotificationType.AppointmentBooked, full, full.Doctor.UserId);
        return ServiceResult<AppointmentDto>.Ok(Map(full));
    }

    public async Task<ServiceResult<AppointmentDto>> RescheduleAsync(RescheduleRequest r, CancellationToken ct = default)
    {
        var start = AsUtc(r.NewStartUtc);
        if (start <= _clock.UtcNow) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.Invalid, "Choose a future time.");

        var a = await _uow.Appointments.Query(true).FirstOrDefaultAsync(x => x.Id == r.AppointmentId && x.PatientId == r.PatientId, ct);
        if (a is null) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound);
        if (a.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed)) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.InvalidState);

        var problem = await CheckSlotAsync(a.DoctorId, start, ct);
        if (problem is not null) return ServiceResult<AppointmentDto>.Fail(problem);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var length = a.EndUtc - a.StartUtc;
        a.StartUtc = start;
        a.EndUtc = start + length;
        a.Status = AppointmentStatus.Pending;       // the doctor confirms the new time
        a.ReminderSentAtUtc = null;
        var pendingPayment = await _db.Payments.FirstOrDefaultAsync(p => p.AppointmentId == a.Id
            && p.Type == PaymentType.ConsultationFee && p.Status == PaymentStatus.Pending, ct);
        if (pendingPayment is not null) pendingPayment.DueDateUtc = start;
        try
        {
            await _uow.CompleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            return ServiceResult<AppointmentDto>.Fail(ErrorCodes.SlotTaken);
        }

        var full = await LoadFullAsync(a.Id, ct);
        if (full is null) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound);
        await NotifyAsync(NotificationType.AppointmentRescheduled, full, full.Doctor.UserId);
        return ServiceResult<AppointmentDto>.Ok(Map(full));
    }

    // ---------- status changes ----------
    public Task<ServiceResult> CancelAsync(int appointmentId, int patientId, CancellationToken ct = default) =>
        TransitionAsync(appointmentId, a => a.PatientId == patientId, AppointmentStatus.Cancelled, "Cancelled by the patient",
            NotificationType.AppointmentCancelled, false, true, ct);

    public Task<ServiceResult> ConfirmAsync(int appointmentId, int doctorId, CancellationToken ct = default) =>
        TransitionAsync(appointmentId, a => a.DoctorId == doctorId, AppointmentStatus.Confirmed, null,
            NotificationType.AppointmentConfirmed, true, false, ct);

    public Task<ServiceResult> RejectAsync(int appointmentId, int doctorId, string? reason, CancellationToken ct = default) =>
        TransitionAsync(appointmentId, a => a.DoctorId == doctorId, AppointmentStatus.Rejected, reason,
            NotificationType.AppointmentRejected, true, false, ct);

    public Task<ServiceResult> CompleteAsync(int appointmentId, CancellationToken ct = default) =>
        TransitionAsync(appointmentId, _ => true, AppointmentStatus.Completed, null, null, false, false, ct);

    public Task<ServiceResult> AdminCancelAsync(int appointmentId, string? reason, CancellationToken ct = default) =>
        // No notification here: AdminAppointmentService (the only caller) notifies the patient and the doctor with the reason,
        // so sending here too gave each of them two "Appointment cancelled" messages.
        TransitionAsync(appointmentId, _ => true, AppointmentStatus.Cancelled, string.IsNullOrWhiteSpace(reason) ? "Cancelled by the clinic" : reason,
            null, false, false, ct);

    // ---------- queries ----------
    public async Task<ServiceResult<AppointmentDto>> GetByIdAsync(int appointmentId, CancellationToken ct = default)
    {
        var a = await LoadFullAsync(appointmentId, ct);
        return a is null ? ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound) : ServiceResult<AppointmentDto>.Ok(Map(a));
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetForPatientAsync(int patientId, AppointmentStatus? status = null, CancellationToken ct = default)
    {
        var q = Full().Where(a => a.PatientId == patientId);
        if (status is AppointmentStatus s) q = q.Where(a => a.Status == s);
        return (await q.OrderByDescending(a => a.StartUtc).ToListAsync(ct)).Select(Map).ToList();
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetForDoctorAsync(int doctorId, DateTime? fromUtc = null, DateTime? toUtc = null, AppointmentStatus? status = null, CancellationToken ct = default)
    {
        var q = Full().Where(a => a.DoctorId == doctorId);
        if (fromUtc is DateTime f) q = q.Where(a => a.StartUtc >= f);
        if (toUtc is DateTime t) q = q.Where(a => a.StartUtc < t);
        if (status is AppointmentStatus s) q = q.Where(a => a.Status == s);
        return (await q.OrderBy(a => a.StartUtc).ToListAsync(ct)).Select(Map).ToList();
    }

    public async Task<PagedResult<AppointmentDto>> GetAllAsync(AppointmentFilter filter, CancellationToken ct = default)
    {
        var q = Full();
        if (filter.Status is AppointmentStatus s) q = q.Where(a => a.Status == s);
        if (filter.FromUtc is DateTime f) q = q.Where(a => a.StartUtc >= f);
        if (filter.ToUtc is DateTime t) q = q.Where(a => a.StartUtc < t);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            q = q.Where(a => a.Patient.User.FullName.Contains(term) || a.Doctor.User.FullName.Contains(term) || a.BookingReference.Contains(term));
        }
        var page = Math.Max(1, filter.Page);
        var size = Math.Clamp(filter.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.StartUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<AppointmentDto>(items.Select(Map).ToList(), total, page, size);
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetUpcomingAsync(TimeSpan window, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var due = await _uow.Appointments.GetDueForReminderAsync(now, now + window, ct);
        var ids = due.Select(a => a.Id).ToList();
        if (ids.Count == 0) return new List<AppointmentDto>();
        return (await Full().Where(a => ids.Contains(a.Id)).OrderBy(a => a.StartUtc).ToListAsync(ct)).Select(Map).ToList();
    }

    public async Task<ServiceResult> MarkReminderSentAsync(int appointmentId, CancellationToken ct = default)
    {
        var a = await _uow.Appointments.GetByIdAsync(appointmentId, ct);
        if (a is null) return ServiceResult.Fail(ErrorCodes.NotFound);
        a.ReminderSentAtUtc = _clock.UtcNow;
        await _uow.CompleteAsync(ct);
        return ServiceResult.Ok();
    }

    public Task<bool> HasRelationshipAsync(int doctorId, int patientId, CancellationToken ct = default) =>
        _uow.Appointments.Query().AnyAsync(a => a.DoctorId == doctorId && a.PatientId == patientId
            && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Rejected, ct);
}
