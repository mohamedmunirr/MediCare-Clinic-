using MediCare.Data.Entities;
using MediCare.Data.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Data.Repositories;

public interface IDoctorRepository : IGenericRepository<DoctorProfile>
{
    Task<(IReadOnlyList<DoctorProfile> Items, int Total)> SearchApprovedAsync(
        string? name, int? specializationId, string? city, int page, int pageSize, CancellationToken ct = default);
    // Same filters as SearchApprovedAsync but without paging, ordered by name. Used when a result must be filtered by availability first.
    Task<IReadOnlyList<DoctorProfile>> ListApprovedAsync(string? name, int? specializationId, string? city, int limit, CancellationToken ct = default);
    Task<DoctorProfile?> GetWithDetailsAsync(int id, CancellationToken ct = default);
}

public interface IPatientRepository : IGenericRepository<PatientProfile>
{
    Task<PatientProfile?> GetByUserIdAsync(string userId, CancellationToken ct = default);
}

public interface IAppointmentRepository : IGenericRepository<Appointment>
{
    Task<IReadOnlyList<Appointment>> GetForDoctorAsync(int doctorId, DateTime? fromUtc, DateTime? toUtc, AppointmentStatus? status, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> GetForPatientAsync(int patientId, AppointmentStatus? status, CancellationToken ct = default);
    Task<bool> IsSlotTakenAsync(int doctorId, DateTime startUtc, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> GetDueForReminderAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}

public interface IMedicalRecordRepository : IGenericRepository<MedicalRecord>
{
    Task<IReadOnlyList<MedicalRecord>> GetByPatientAsync(int patientId, CancellationToken ct = default);
    Task<MedicalRecord?> GetByAppointmentAsync(int appointmentId, CancellationToken ct = default);
}

public class DoctorRepository : GenericRepository<DoctorProfile>, IDoctorRepository
{
    public DoctorRepository(ApplicationDbContext db) : base(db) { }

    public async Task<(IReadOnlyList<DoctorProfile> Items, int Total)> SearchApprovedAsync(
        string? name, int? specializationId, string? city, int page, int pageSize, CancellationToken ct = default)
    {
        var q = ApprovedQuery(name, specializationId, city);
        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(d => d.User.FullName).ThenBy(d => d.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<DoctorProfile>> ListApprovedAsync(
        string? name, int? specializationId, string? city, int limit, CancellationToken ct = default) =>
        await ApprovedQuery(name, specializationId, city).OrderBy(d => d.User.FullName).ThenBy(d => d.Id).Take(limit).ToListAsync(ct);

    // Approved doctors only. Name and city match any part of the text, ignoring case (LIKE is case-insensitive on SQL Server's
    // default collation and on SQLite for ASCII). Wildcard characters typed by the user are matched literally.
    private IQueryable<DoctorProfile> ApprovedQuery(string? name, int? specializationId, string? city)
    {
        var q = Db.DoctorProfiles.AsNoTracking()
            .Include(d => d.User)
            .Include(d => d.DoctorSpecializations).ThenInclude(x => x.Specialization)
            .Where(d => d.Status == DoctorStatus.Approved);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var pattern = LikeContains(name);
            q = q.Where(d => EF.Functions.Like(d.User.FullName, pattern, "\\"));
        }
        if (specializationId is int sid) q = q.Where(d => d.DoctorSpecializations.Any(x => x.SpecializationId == sid));
        if (!string.IsNullOrWhiteSpace(city))
        {
            var pattern = LikeContains(city);
            q = q.Where(d => EF.Functions.Like(d.City, pattern, "\\"));
        }
        return q;
    }

    private static string LikeContains(string text) =>
        "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[") + "%";

    public Task<DoctorProfile?> GetWithDetailsAsync(int id, CancellationToken ct = default) =>
        Db.DoctorProfiles.AsNoTracking()
            .Include(d => d.User)
            .Include(d => d.DoctorSpecializations).ThenInclude(x => x.Specialization)
            .Include(d => d.WorkingHours)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
}

public class PatientRepository : GenericRepository<PatientProfile>, IPatientRepository
{
    public PatientRepository(ApplicationDbContext db) : base(db) { }
    public Task<PatientProfile?> GetByUserIdAsync(string userId, CancellationToken ct = default) =>
        Db.PatientProfiles.Include(p => p.User).FirstOrDefaultAsync(p => p.UserId == userId, ct);
}

public class AppointmentRepository : GenericRepository<Appointment>, IAppointmentRepository
{
    public AppointmentRepository(ApplicationDbContext db) : base(db) { }

    public async Task<IReadOnlyList<Appointment>> GetForDoctorAsync(int doctorId, DateTime? fromUtc, DateTime? toUtc, AppointmentStatus? status, CancellationToken ct = default)
    {
        var q = Db.Appointments.AsNoTracking().Include(a => a.Patient).ThenInclude(p => p.User).Where(a => a.DoctorId == doctorId);
        if (fromUtc is DateTime f) q = q.Where(a => a.StartUtc >= f);
        if (toUtc is DateTime t) q = q.Where(a => a.StartUtc < t);
        if (status is AppointmentStatus s) q = q.Where(a => a.Status == s);
        return await q.OrderBy(a => a.StartUtc).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Appointment>> GetForPatientAsync(int patientId, AppointmentStatus? status, CancellationToken ct = default)
    {
        var q = Db.Appointments.AsNoTracking().Include(a => a.Doctor).ThenInclude(d => d.User).Where(a => a.PatientId == patientId);
        if (status is AppointmentStatus s) q = q.Where(a => a.Status == s);
        return await q.OrderByDescending(a => a.StartUtc).ToListAsync(ct);
    }

    public Task<bool> IsSlotTakenAsync(int doctorId, DateTime startUtc, CancellationToken ct = default) =>
        Db.Appointments.AnyAsync(a => a.DoctorId == doctorId && a.StartUtc == startUtc &&
            (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Completed), ct);

    public async Task<IReadOnlyList<Appointment>> GetDueForReminderAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        await Db.Appointments.AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Confirmed && a.ReminderSentAtUtc == null && a.StartUtc >= fromUtc && a.StartUtc <= toUtc)
            .ToListAsync(ct);
}

public class MedicalRecordRepository : GenericRepository<MedicalRecord>, IMedicalRecordRepository
{
    public MedicalRecordRepository(ApplicationDbContext db) : base(db) { }

    public async Task<IReadOnlyList<MedicalRecord>> GetByPatientAsync(int patientId, CancellationToken ct = default) =>
        await Db.MedicalRecords.AsNoTracking().Include(r => r.Documents).Include(r => r.Prescription)
            .Where(r => r.PatientId == patientId).OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);

    public Task<MedicalRecord?> GetByAppointmentAsync(int appointmentId, CancellationToken ct = default) =>
        Db.MedicalRecords.Include(r => r.Documents).FirstOrDefaultAsync(r => r.AppointmentId == appointmentId, ct);
}
