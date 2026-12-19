using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Admin;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Infrastructure;

namespace MediCare.Services.Fakes;

// Owner: Natalie. Replace with real implementations (reports read the DB read-only).
public class FakeSpecializationService : FakeBase, ISpecializationService
{
    private readonly FakeStore _s;
    public FakeSpecializationService(FakeStore s) => _s = s;

    public Task<IReadOnlyList<SpecializationDto>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SpecializationDto>>(_s.Specs.ToList());

    public Task<ServiceResult<int>> AddAsync(string name, CancellationToken ct = default)
    {
        if (MediCare.Services.Admin.AdminRules.ValidateSpecializationName(name) is { } bad) return Fail<int>(bad.ErrorCode!, bad.Message);
        if (_s.Specs.Any(x => x.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))) return Fail<int>(ErrorCodes.Invalid, $"{name.Trim()} already exists.");
        lock (_s.Lock) { var id = _s.Specs.Count == 0 ? 1 : _s.Specs.Max(x => x.Id) + 1; _s.Specs.Add(new SpecializationDto(id, name.Trim(), 0)); return Ok(id); }
    }

    public Task<ServiceResult> RemoveAsync(int id, CancellationToken ct = default)
    {
        var s = _s.Specs.FirstOrDefault(x => x.Id == id);
        if (s is null) return Fail(ErrorCodes.NotFound);
        if (s.DoctorCount > 0) return Fail(ErrorCodes.InvalidState, "Specialization is in use.");
        _s.Specs.Remove(s);
        return Ok();
    }
}

public class FakeClinicSettingsService : FakeBase, IClinicSettingsService
{
    private readonly FakeStore _s;
    public FakeClinicSettingsService(FakeStore s) => _s = s;
    public Task<ClinicSettingsDto> GetAsync(CancellationToken ct = default) => Task.FromResult(_s.Settings);
    public Task<ServiceResult> SaveAsync(ClinicSettingsDto settings, CancellationToken ct = default)
    {
        if (MediCare.Services.Admin.AdminRules.ValidateSettings(settings) is { } bad) return Task.FromResult(bad);
        _s.Settings = settings with { ClinicName = settings.ClinicName.Trim() };
        return Ok();
    }
}

public class FakeAdminService : IAdminService
{
    private readonly FakeStore _s;
    public FakeAdminService(FakeStore s) => _s = s;

    public Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default) =>
        Task.FromResult(new DashboardSummaryDto(_s.Appointments.Count, _s.Doctors.Count(d => d.Status == DoctorStatus.Approved), _s.Patients.Count,
            _s.Payments.Where(p => p.Status == PaymentStatus.Paid && p.Type == PaymentType.ConsultationFee).Sum(p => p.Amount),   // same rule as AdminService
            _s.Doctors.Count(d => d.Status == DoctorStatus.Pending)));
}

public class FakeReportService : FakeBase, IReportService
{
    private readonly FakeStore _s;
    private readonly IClinicClock _clock;
    public FakeReportService(FakeStore s, IClinicClock? clock = null) { _s = s; _clock = clock ?? new ClinicClock(); }

    // Reads the store's payments (same rows as the database): online payments show as Paid before the visit,
    // Completed cash visits show as Paid, and Cancelled/Rejected visits are excluded like ReportService does.
    // Rows are converted to clinic-local time because ReportMath buckets by calendar year/month.
    private IEnumerable<ReportMath.PaymentRow> Payments()
    {
        var visits = _s.Appointments
            .Where(a => a.Status is AppointmentStatus.Completed or AppointmentStatus.Pending or AppointmentStatus.Confirmed)
            .ToDictionary(a => a.Id);
        return _s.Payments
            .Where(p => p.Type == PaymentType.ConsultationFee && visits.ContainsKey(p.AppointmentId))
            .Select(p => new ReportMath.PaymentRow(_clock.ToClinicTime(visits[p.AppointmentId].StartUtc), p.Status, p.Amount, visits[p.AppointmentId].Specialty));
    }

    public Task<IReadOnlyList<MonthlyPoint>> MonthlyAppointmentsAsync(int year, CancellationToken ct = default) =>
        Task.FromResult(ReportMath.Monthly(year,
            _s.Appointments.Select(a => new ReportMath.VisitRow(_clock.ToClinicTime(a.StartUtc))), Payments()));

    public Task<IReadOnlyList<NamedCount>> TopSpecializationsAsync(int take, CancellationToken ct = default) =>
        Task.FromResult(ReportMath.Top(_s.Appointments.Select(a => a.Specialty), take));

    public Task<IReadOnlyList<NamedCount>> TopDoctorsAsync(int take, CancellationToken ct = default) =>
        Task.FromResult(ReportMath.Top(_s.Appointments.Select(a => a.DoctorName), take));

    public Task<DemographicsDto> DemographicsAsync(CancellationToken ct = default) =>
        Task.FromResult(ReportMath.Demographics(
            _s.Patients.Select(p => new ReportMath.PersonRow(p.Gender, p.DateOfBirth)),
            _clock.ClinicDate(_clock.UtcNow)));

    public Task<RevenueReportDto> RevenueAsync(int year, CancellationToken ct = default) =>
        Task.FromResult(ReportMath.Revenue(year, Payments()));

    public Task<ServiceResult<byte[]>> ExportAsync(string format, int year, CancellationToken ct = default) =>
        ReportExporter.ExportAsync(this, format, year, ct, _clock);
}
