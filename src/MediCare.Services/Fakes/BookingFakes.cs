using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Fakes;

// Owner: Mohamed. Replace with real implementations in feature/discovery and feature/availability-booking.
public class FakeDoctorDiscoveryService : FakeBase, IDoctorDiscoveryService
{
    private readonly FakeStore _s;
    public FakeDoctorDiscoveryService(FakeStore s) => _s = s;

    public Task<ServiceResult<PagedResult<DoctorCardDto>>> SearchAsync(DoctorFilter f, CancellationToken ct = default)
    {
        var q = _s.Doctors.Where(d => d.Status == DoctorStatus.Approved);
        if (!string.IsNullOrWhiteSpace(f.Name)) q = q.Where(d => d.FullName.Contains(f.Name, StringComparison.OrdinalIgnoreCase));
        if (f.SpecializationId is int sid) q = q.Where(d => d.SpecializationId == sid);
        if (!string.IsNullOrWhiteSpace(f.City)) q = q.Where(d => d.City.Equals(f.City, StringComparison.OrdinalIgnoreCase));
        var cards = q.Select(d => new DoctorCardDto(d.Id, d.FullName, d.Specialty, d.City, d.Fee, DateTime.UtcNow.Date.AddDays(1).AddHours(9), d.ImageUrl));
        return Ok(Page(cards, f.Page, f.PageSize));
    }

    public Task<ServiceResult<DoctorDetailsDto>> GetProfileAsync(int doctorId, CancellationToken ct = default)
    {
        var d = _s.Doctors.FirstOrDefault(x => x.Id == doctorId && x.Status == DoctorStatus.Approved);
        if (d is null) return Fail<DoctorDetailsDto>(ErrorCodes.NotFound);
        return Ok(new DoctorDetailsDto(d.Id, d.FullName, d.Specialty, d.City, d.Hospital, d.Bio, d.Fee, d.SlotMinutes, d.YearsExperience, d.ImageUrl, _s.Schedules[d.Id].Weekly));
    }
}

public class FakeAvailabilityService : IAvailabilityService
{
    private readonly FakeStore _s;
    public FakeAvailabilityService(FakeStore s) => _s = s;

    // Fake simplification: working hours are treated as UTC. The real service converts from the clinic time zone.
    public Task<ServiceResult<IReadOnlyList<SlotDto>>> GetSlotsAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var list = new List<SlotDto>();
        if (toUtc > fromUtc && _s.Schedules.TryGetValue(doctorId, out var sch))
        {
            for (var date = DateOnly.FromDateTime(fromUtc); date <= DateOnly.FromDateTime(toUtc); date = date.AddDays(1))
            {
                var day = sch.Weekly.FirstOrDefault(w => w.Day == date.DayOfWeek);
                if (day is null || day.IsOff || sch.Vacations.Any(v => date >= v.From && date <= v.To)) continue;
                var start = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) + day.From;
                var end = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) + day.To;
                for (var t = start; t.AddMinutes(sch.SlotMinutes) <= end; t = t.AddMinutes(sch.SlotMinutes))
                    if (t >= fromUtc && t < toUtc)
                        list.Add(new SlotDto(t, t.AddMinutes(sch.SlotMinutes), t > DateTime.UtcNow && !IsTaken(doctorId, t)));
            }
        }
        return Task.FromResult(ServiceResult<IReadOnlyList<SlotDto>>.Ok(list));
    }

    public async Task<IReadOnlyList<SlotDto>> GetSlotsAsync(int doctorId, DateOnly date, CancellationToken ct = default)
    {
        var fromUtc = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toUtc = fromUtc.AddDays(1);
        var r = await GetSlotsAsync(doctorId, fromUtc, toUtc, ct);
        return r.Success && r.Data is not null ? r.Data : Array.Empty<SlotDto>();
    }

    public async Task<bool> IsSlotFreeAsync(int doctorId, DateTime startUtc, CancellationToken ct = default)
    {
        var r = await GetSlotsAsync(doctorId, startUtc, startUtc.AddMinutes(1), ct);
        return r.Data!.Any(s => s.StartUtc == startUtc && s.Available);
    }

    private bool IsTaken(int doctorId, DateTime start) => _s.Appointments.Any(a => a.DoctorId == doctorId && a.StartUtc == start &&
        a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.Completed);
}

public class FakeAppointmentService : FakeBase, IAppointmentService
{
    private readonly FakeStore _s;
    private readonly IAvailabilityService _availability;
    public FakeAppointmentService(FakeStore s, IAvailabilityService availability) { _s = s; _availability = availability; }

    public async Task<ServiceResult<AppointmentDto>> BookAsync(BookAppointmentRequest r, CancellationToken ct = default)
    {
        var d = _s.Doctors.FirstOrDefault(x => x.Id == r.DoctorId && x.Status == DoctorStatus.Approved);
        var p = _s.Patients.FirstOrDefault(x => x.Id == r.PatientId && x.IsActive);
        if (d is null || p is null) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound);
        if (!await _availability.IsSlotFreeAsync(r.DoctorId, r.StartUtc, ct)) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.SlotTaken);
        if (!Enum.IsDefined(r.Mode) || !Enum.IsDefined(r.PaymentMethod)) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.Invalid);
        lock (_s.Lock)
        {
            var id = _s.NextId++;
            var a = new AppointmentDto(id, "MC-" + (10000 + id), d.Id, d.FullName, d.Specialty, p.Id, p.FullName,
                r.StartUtc, r.StartUtc.AddMinutes(d.SlotMinutes), AppointmentStatus.Pending, r.Type, r.Reason, d.Fee, r.Mode);
            _s.Appointments.Add(a);
            // Same rule as the real service: a Pending consultation-fee payment is created with the booking.
            var paymentId = _s.Payments.Count == 0 ? 1 : _s.Payments.Max(x => x.Id) + 1;
            _s.Payments.Add(new PaymentDto(paymentId, a.Id, a.Fee, a.StartUtc, null, r.PaymentMethod, PaymentStatus.Pending, PaymentType.ConsultationFee));
            return ServiceResult<AppointmentDto>.Ok(a);
        }
    }

    // Mirrors AppointmentService: Completed collects a Pending cash payment; Cancelled/Rejected refunds a Paid one.
    private void SyncPayment(AppointmentDto a, AppointmentStatus to)
    {
        var index = _s.Payments.FindIndex(p => p.AppointmentId == a.Id && p.Type == PaymentType.ConsultationFee);
        if (index < 0) return;
        var payment = _s.Payments[index];
        if (to == AppointmentStatus.Completed && payment.Status == PaymentStatus.Pending)
            _s.Payments[index] = payment with { Status = PaymentStatus.Paid, PaidAtUtc = DateTime.UtcNow };
        else if (to is AppointmentStatus.Cancelled or AppointmentStatus.Rejected && payment.Status == PaymentStatus.Paid)
            _s.Payments[index] = payment with { Status = PaymentStatus.Refunded };
    }

    private Task<ServiceResult> SetStatus(int id, AppointmentStatus st, Func<AppointmentDto, bool>? guard = null)
    {
        lock (_s.Lock)
        {
            var i = _s.Appointments.FindIndex(a => a.Id == id);
            if (i < 0) return Fail(ErrorCodes.NotFound);
            if (guard is not null && !guard(_s.Appointments[i])) return Fail(ErrorCodes.NotAllowed);
            _s.Appointments[i] = _s.Appointments[i] with { Status = st };
            SyncPayment(_s.Appointments[i], st);
            return Ok();
        }
    }

    public Task<ServiceResult> CancelAsync(int appointmentId, int patientId, CancellationToken ct = default) =>
        SetStatus(appointmentId, AppointmentStatus.Cancelled, a => a.PatientId == patientId);
    public Task<ServiceResult> ConfirmAsync(int appointmentId, int doctorId, CancellationToken ct = default) =>
        SetStatus(appointmentId, AppointmentStatus.Confirmed, a => a.DoctorId == doctorId && a.Status == AppointmentStatus.Pending);
    public Task<ServiceResult> RejectAsync(int appointmentId, int doctorId, string? reason, CancellationToken ct = default) =>
        SetStatus(appointmentId, AppointmentStatus.Rejected, a => a.DoctorId == doctorId && a.Status == AppointmentStatus.Pending);
    public Task<ServiceResult> CompleteAsync(int appointmentId, CancellationToken ct = default) =>
        SetStatus(appointmentId, AppointmentStatus.Completed, a => a.Status == AppointmentStatus.Confirmed);
    public async Task<ServiceResult> AdminCancelAsync(int appointmentId, string? reason, CancellationToken ct = default)
    {
        var r = await SetStatus(appointmentId, AppointmentStatus.Cancelled, a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed);
        if (r.Success) lock (_s.Lock) _s.CancelReasons[appointmentId] = reason;
        return r;
    }

    public async Task<ServiceResult<AppointmentDto>> RescheduleAsync(RescheduleRequest r, CancellationToken ct = default)
    {
        var old = _s.Appointments.FirstOrDefault(a => a.Id == r.AppointmentId && a.PatientId == r.PatientId);
        if (old is null) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.NotFound);
        if (!await _availability.IsSlotFreeAsync(old.DoctorId, r.NewStartUtc, ct)) return ServiceResult<AppointmentDto>.Fail(ErrorCodes.SlotTaken);
        lock (_s.Lock)
        {
            var i = _s.Appointments.FindIndex(a => a.Id == r.AppointmentId);
            _s.Appointments[i] = old with { StartUtc = r.NewStartUtc, EndUtc = r.NewStartUtc + (old.EndUtc - old.StartUtc), Status = AppointmentStatus.Pending };
            var p = _s.Payments.FindIndex(x => x.AppointmentId == old.Id && x.Type == PaymentType.ConsultationFee && x.Status == PaymentStatus.Pending);
            if (p >= 0) _s.Payments[p] = _s.Payments[p] with { DueDateUtc = r.NewStartUtc };
            return ServiceResult<AppointmentDto>.Ok(_s.Appointments[i]);
        }
    }

    public Task<ServiceResult<AppointmentDto>> GetByIdAsync(int appointmentId, CancellationToken ct = default)
    {
        var a = _s.Appointments.FirstOrDefault(x => x.Id == appointmentId);
        return a is null ? Fail<AppointmentDto>(ErrorCodes.NotFound) : Ok(a);
    }

    public Task<IReadOnlyList<AppointmentDto>> GetForPatientAsync(int patientId, AppointmentStatus? status = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AppointmentDto>>(_s.Appointments.Where(a => a.PatientId == patientId && (status is null || a.Status == status)).OrderByDescending(a => a.StartUtc).ToList());

    public Task<IReadOnlyList<AppointmentDto>> GetForDoctorAsync(int doctorId, DateTime? fromUtc = null, DateTime? toUtc = null, AppointmentStatus? status = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AppointmentDto>>(_s.Appointments.Where(a => a.DoctorId == doctorId
            && (fromUtc is null || a.StartUtc >= fromUtc) && (toUtc is null || a.StartUtc < toUtc) && (status is null || a.Status == status))
            .OrderBy(a => a.StartUtc).ToList());

    public Task<PagedResult<AppointmentDto>> GetAllAsync(AppointmentFilter f, CancellationToken ct = default)
    {
        var q = _s.Appointments.AsEnumerable();
        if (f.Status is AppointmentStatus st) q = q.Where(a => a.Status == st);
        if (f.FromUtc is DateTime from) q = q.Where(a => a.StartUtc >= from);
        if (f.ToUtc is DateTime to) q = q.Where(a => a.StartUtc < to);
        if (!string.IsNullOrWhiteSpace(f.Search))
            q = q.Where(a => a.PatientName.Contains(f.Search, StringComparison.OrdinalIgnoreCase) || a.DoctorName.Contains(f.Search, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(Page(q.OrderByDescending(a => a.StartUtc), f.Page, f.PageSize));
    }

    public Task<IReadOnlyList<AppointmentDto>> GetUpcomingAsync(TimeSpan window, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AppointmentDto>>(_s.Appointments.Where(a => a.Status == AppointmentStatus.Confirmed
            && a.StartUtc > DateTime.UtcNow && a.StartUtc <= DateTime.UtcNow + window).ToList());

    public Task<ServiceResult> MarkReminderSentAsync(int appointmentId, CancellationToken ct = default) => Ok();

    public Task<bool> HasRelationshipAsync(int doctorId, int patientId, CancellationToken ct = default) =>
        Task.FromResult(_s.Appointments.Any(a => a.DoctorId == doctorId && a.PatientId == patientId));
}
