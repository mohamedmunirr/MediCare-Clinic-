using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Services.Admin;

// Owner: Ashraf (admin side). Real IReportService. Reads the database directly and read-only (the agreed exception
// for reports). Rows for one year are projected to small records and summed in memory by ReportMath, which keeps the
// numbers identical to the Fake and works on every EF provider (SQLite cannot SUM decimals in SQL).
public class ReportService : IReportService
{
    private readonly ApplicationDbContext _db;
    private readonly IClinicClock _clock;

    public ReportService(ApplicationDbContext db, IClinicClock? clock = null)
    {
        _db = db;
        _clock = clock ?? new ClinicClock();
    }

    // A report year is the Cairo clinic year: 1 Jan 00:00 clinic time to the next 1 Jan 00:00 clinic time, as UTC.
    private (DateTime FromUtc, DateTime ToUtc) YearRange(int year) =>
        (_clock.ToUtc(new DateOnly(year, 1, 1), TimeSpan.Zero), _clock.ToUtc(new DateOnly(year + 1, 1, 1), TimeSpan.Zero));

    // Primary specialization name, or the first one, or "Unassigned".
    private IQueryable<ReportMath.PaymentRow> PaymentRowsUtc(DateTime fromUtc, DateTime toUtc) =>
        _db.Payments.AsNoTracking()
            .Where(p => p.Type == PaymentType.ConsultationFee && p.Appointment.StartUtc >= fromUtc && p.Appointment.StartUtc < toUtc
                && p.Appointment.Status != AppointmentStatus.Cancelled && p.Appointment.Status != AppointmentStatus.Rejected)
            .Select(p => new ReportMath.PaymentRow(p.Appointment.StartUtc, p.Status, p.Amount,
                p.Appointment.Doctor.DoctorSpecializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization.Name).FirstOrDefault() ?? "Unassigned"));

    // ReportMath buckets by calendar year/month, so rows are handed over in clinic-local time.
    private async Task<List<ReportMath.PaymentRow>> PaymentRowsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct) =>
        (await PaymentRowsUtc(fromUtc, toUtc).ToListAsync(ct))
            .Select(p => p with { AppointmentStartUtc = _clock.ToClinicTime(p.AppointmentStartUtc) })
            .ToList();

    public async Task<IReadOnlyList<MonthlyPoint>> MonthlyAppointmentsAsync(int year, CancellationToken ct = default)
    {
        var (fromUtc, toUtc) = YearRange(year);
        var visitRows = await _db.Appointments.AsNoTracking().Where(a => a.StartUtc >= fromUtc && a.StartUtc < toUtc)
            .Select(a => new ReportMath.VisitRow(a.StartUtc)).ToListAsync(ct);
        var visits = visitRows.Select(v => new ReportMath.VisitRow(_clock.ToClinicTime(v.StartUtc)));
        var payments = await PaymentRowsAsync(fromUtc, toUtc, ct);
        return ReportMath.Monthly(year, visits, payments);
    }

    public async Task<IReadOnlyList<NamedCount>> TopSpecializationsAsync(int take, CancellationToken ct = default)
    {
        var rows = await _db.Appointments.AsNoTracking()
            .GroupBy(a => a.Doctor.DoctorSpecializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization.Name).FirstOrDefault() ?? "Unassigned")
            .Select(g => new NamedCount(g.Key, g.Count()))
            .ToListAsync(ct);
        return rows.OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(Math.Max(0, take)).ToList();
    }

    public async Task<IReadOnlyList<NamedCount>> TopDoctorsAsync(int take, CancellationToken ct = default)
    {
        var counts = await _db.Appointments.AsNoTracking()
            .GroupBy(a => a.DoctorId)
            .Select(g => new { DoctorId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var top = counts;   // one row per doctor: small, so names are joined in memory
        var ids = top.Select(x => x.DoctorId).ToList();
        var names = await _db.DoctorProfiles.AsNoTracking().Where(d => ids.Contains(d.Id))
            .Select(d => new { d.Id, d.User.FullName }).ToDictionaryAsync(d => d.Id, d => d.FullName, ct);
        return top.Select(x => new NamedCount(names.GetValueOrDefault(x.DoctorId, "Doctor " + x.DoctorId), x.Count))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(Math.Max(0, take)).ToList();
    }

    public async Task<DemographicsDto> DemographicsAsync(CancellationToken ct = default)
    {
        var people = await _db.PatientProfiles.AsNoTracking()
            .Select(p => new ReportMath.PersonRow(p.Gender, p.DateOfBirth)).ToListAsync(ct);
        return ReportMath.Demographics(people, _clock.ClinicDate(_clock.UtcNow));
    }

    public async Task<RevenueReportDto> RevenueAsync(int year, CancellationToken ct = default)
    {
        var (fromUtc, toUtc) = YearRange(year);
        return ReportMath.Revenue(year, await PaymentRowsAsync(fromUtc, toUtc, ct));
    }

    public Task<ServiceResult<byte[]>> ExportAsync(string format, int year, CancellationToken ct = default) =>
        ReportExporter.ExportAsync(this, format, year, ct, _clock);
}
