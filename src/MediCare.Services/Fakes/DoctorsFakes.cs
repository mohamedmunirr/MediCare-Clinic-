using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Fakes;

// Owner: Leqaa. Replace with real implementations feature by feature.
public class FakeDoctorProfileService : FakeBase, IDoctorProfileService
{
    private readonly FakeStore _s;
    public FakeDoctorProfileService(FakeStore s) => _s = s;

    public Task<ServiceResult<int>> CreatePendingAsync(CreateDoctorProfileRequest r, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var id = _s.NextId++;
            var spec = _s.Specs.FirstOrDefault(x => x.Id == r.SpecializationId)?.Name ?? "General";
            var slotMinutes = _s.Settings.DefaultSlotMinutes;
            _s.Doctors.Add(new DoctorProfileDto(id, r.UserId, r.FullName, r.SpecializationId, spec, r.City, r.Hospital, r.Bio, r.Fee, slotMinutes, DoctorStatus.Pending, null));
            _s.Schedules[id] = _s.Schedules[1] with { DoctorId = id, SlotMinutes = slotMinutes };
            _s.RefreshSpecCounts();
            return Ok(id);
        }
    }

    public Task<ServiceResult> SetStatusAsync(int doctorId, DoctorStatus status, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var i = _s.Doctors.FindIndex(d => d.Id == doctorId);
            if (i < 0) return Fail(ErrorCodes.NotFound);
            _s.Doctors[i] = _s.Doctors[i] with { Status = status };
            return Ok();
        }
    }

    public Task<bool> IsApprovedAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(_s.Doctors.Any(d => d.UserId == userId && d.Status == DoctorStatus.Approved) || userId == "dev-doctor");

    public Task<ServiceResult<DoctorProfileDto>> GetAsync(int doctorId, CancellationToken ct = default)
    {
        var d = _s.Doctors.FirstOrDefault(x => x.Id == doctorId);
        return d is null ? Fail<DoctorProfileDto>(ErrorCodes.NotFound) : Ok(d);
    }

    public Task<ServiceResult<AdminDoctorDetailDto>> GetForAdminAsync(int doctorId, CancellationToken ct = default)
    {
        var d = _s.Doctors.FirstOrDefault(x => x.Id == doctorId);
        if (d is null) return Fail<AdminDoctorDetailDto>(ErrorCodes.NotFound);
        var account = _s.Accounts.FirstOrDefault(a => a.DoctorId == doctorId);
        var demo = _s.DemoDoctors.GetValueOrDefault(doctorId);
        // Seeded demo doctors show the same contact/license as the seeded database; new fake accounts use their own record.
        return Ok(new AdminDoctorDetailDto(d,
            demo?.Email ?? account?.Email,
            demo?.Phone ?? account?.Phone,
            demo?.LicenseNumber ?? account?.LicenseNumber));
    }

    public Task<ServiceResult<DoctorProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default)
    {
        var d = _s.Doctors.FirstOrDefault(x => x.UserId == userId) ?? (userId == "dev-doctor" ? _s.Doctors[0] : null);
        return d is null ? Fail<DoctorProfileDto>(ErrorCodes.NotFound) : Ok(d);
    }

    public Task<ServiceResult> UpdateAsync(int doctorId, UpdateDoctorProfileRequest r, CancellationToken ct = default)
    {
        lock (_s.Lock)
        {
            var i = _s.Doctors.FindIndex(d => d.Id == doctorId);
            if (i < 0) return Fail(ErrorCodes.NotFound);
            _s.Doctors[i] = _s.Doctors[i] with { City = r.City, Hospital = r.Hospital, Bio = r.Bio, Fee = r.Fee, YearsExperience = r.YearsExperience,
                ImageUrl = string.IsNullOrWhiteSpace(r.ProfileImagePath) ? _s.Doctors[i].ImageUrl : r.ProfileImagePath };
            return Ok();
        }
    }

    public Task<IReadOnlyList<DoctorProfileDto>> ListForAdminAsync(DoctorStatus? status = null, string? search = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DoctorProfileDto>>(_s.Doctors
            .Where(d => (status is null || d.Status == status) && (string.IsNullOrWhiteSpace(search) || (d.FullName + " " + d.Specialty + " " + d.City).Contains(search, StringComparison.OrdinalIgnoreCase))).ToList());
}

public class FakeWorkingHoursService : FakeBase, IWorkingHoursService
{
    private readonly FakeStore _s;
    public FakeWorkingHoursService(FakeStore s) => _s = s;

    public Task<ScheduleDto> GetScheduleAsync(int doctorId, CancellationToken ct = default) =>
        Task.FromResult(_s.Schedules.TryGetValue(doctorId, out var x) ? x : _s.Schedules[1] with { DoctorId = doctorId });

    public Task<ServiceResult> SaveWeeklyAsync(int doctorId, int slotMinutes, IReadOnlyList<DayHoursDto> weekly, CancellationToken ct = default)
    {
        var cur = _s.Schedules.TryGetValue(doctorId, out var x) ? x : _s.Schedules[1] with { DoctorId = doctorId };
        _s.Schedules[doctorId] = cur with { SlotMinutes = slotMinutes, Weekly = weekly };
        return Ok();
    }

    public Task<ServiceResult<int>> AddVacationAsync(int doctorId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from) return Fail<int>(ErrorCodes.Invalid);
        var cur = _s.Schedules.TryGetValue(doctorId, out var x) ? x : _s.Schedules[1] with { DoctorId = doctorId };
        var id = _s.NextId++;
        _s.Schedules[doctorId] = cur with { Vacations = cur.Vacations.Append(new VacationDto(id, from, to)).ToList() };
        return Ok(id);
    }

    public Task<ServiceResult> RemoveVacationAsync(int doctorId, int vacationId, CancellationToken ct = default)
    {
        if (!_s.Schedules.TryGetValue(doctorId, out var cur)) return Fail(ErrorCodes.NotFound);
        _s.Schedules[doctorId] = cur with { Vacations = cur.Vacations.Where(v => v.Id != vacationId).ToList() };
        return Ok();
    }
}

public class FakeMedicalRecordService : FakeBase, IMedicalRecordService
{
    private readonly FakeStore _s;
    private readonly IAppointmentServiceLookup _lookup;
    public FakeMedicalRecordService(FakeStore s, IAppointmentServiceLookup lookup) { _s = s; _lookup = lookup; }

    public Task<ServiceResult<MedicalRecordDto>> CreateAsync(int doctorId, CreateMedicalRecordRequest r, CancellationToken ct = default)
    {
        var a = _lookup.Find(r.AppointmentId);
        if (a is null || a.DoctorId != doctorId) return Fail<MedicalRecordDto>(ErrorCodes.NotAllowed);
        lock (_s.Lock)
        {
            var rec = new MedicalRecordDto(_s.NextId++, a.Id, doctorId, a.PatientId, r.Symptoms, r.Diagnosis, r.TreatmentNotes, DateTime.UtcNow, new List<DocumentDto>());
            _s.Records.Add(rec);
            return Ok(rec);
        }
    }

    public Task<IReadOnlyList<MedicalRecordDto>> GetByPatientAsync(int patientId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MedicalRecordDto>>(_s.Records.Where(r => r.PatientId == patientId).OrderByDescending(r => r.CreatedAtUtc).ToList());

    public Task<ServiceResult<IReadOnlyList<MedicalRecordDto>>> GetForDoctorAsync(int doctorId, int patientId, CancellationToken ct = default)
    {
        if (!_lookup.HasRelationship(doctorId, patientId)) return Fail<IReadOnlyList<MedicalRecordDto>>(ErrorCodes.NotAllowed);
        return Ok<IReadOnlyList<MedicalRecordDto>>(_s.Records.Where(r => r.PatientId == patientId).ToList());
    }

    public Task<ServiceResult<DocumentDto>> AddDocumentAsync(int doctorId, int recordId, string fileName, string contentType, Stream content, CancellationToken ct = default)
    {
        var i = _s.Records.FindIndex(r => r.Id == recordId && r.DoctorId == doctorId);
        if (i < 0) return Fail<DocumentDto>(ErrorCodes.NotFound);
        using var ms = new MemoryStream();
        content.CopyTo(ms);
        var doc = new DocumentDto(_s.NextId++, fileName, contentType, ms.Length);
        _s.Documents[doc.Id] = ms.ToArray();
        _s.Records[i] = _s.Records[i] with { Documents = _s.Records[i].Documents.Append(doc).ToList() };
        return Ok(doc);
    }

    public Task<ServiceResult<DocumentContentDto>> GetDocumentAsync(int documentId, CancellationToken ct = default)
    {
        var doc = _s.Records.SelectMany(r => r.Documents).FirstOrDefault(d => d.Id == documentId);
        if (doc is null || !_s.Documents.TryGetValue(documentId, out var bytes)) return Fail<DocumentContentDto>(ErrorCodes.NotFound);
        return Ok(new DocumentContentDto(new MemoryStream(bytes), doc.FileName, doc.ContentType));
    }
}

// Small helper so the records Fake can look at appointments without a circular dependency on the full service.
public interface IAppointmentServiceLookup
{
    MediCare.Services.Contracts.Dtos.AppointmentDto? Find(int id);
    bool HasRelationship(int doctorId, int patientId);
}

public class StoreAppointmentLookup : IAppointmentServiceLookup
{
    private readonly FakeStore _s;
    public StoreAppointmentLookup(FakeStore s) => _s = s;
    public AppointmentDto? Find(int id) => _s.Appointments.FirstOrDefault(a => a.Id == id);
    public bool HasRelationship(int doctorId, int patientId) => _s.Appointments.Any(a => a.DoctorId == doctorId && a.PatientId == patientId);
}

public class FakePrescriptionService : FakeBase, IPrescriptionService
{
    private readonly FakeStore _s;
    public FakePrescriptionService(FakeStore s) => _s = s;

    public Task<ServiceResult<PrescriptionDto>> CreateAsync(int doctorId, CreatePrescriptionRequest r, CancellationToken ct = default)
    {
        if (r.Items is null || r.Items.Count == 0 || r.ValidDays <= 0)
            return Fail<PrescriptionDto>(ErrorCodes.Invalid, "Add at least one medication.");
        if (!string.IsNullOrWhiteSpace(r.Diagnosis) && r.Diagnosis.Trim().Length > 500)
            return Fail<PrescriptionDto>(ErrorCodes.Invalid, "Diagnosis must be 500 characters or fewer.");

        MedicalRecordDto? rec = null;
        int patientId;

        if (r.MedicalRecordId is int recordId && recordId > 0)
        {
            rec = _s.Records.FirstOrDefault(x => x.Id == recordId && x.DoctorId == doctorId);
            if (rec is null) return Fail<PrescriptionDto>(ErrorCodes.NotFound);
            if (_s.Prescriptions.Any(p => p.MedicalRecordId == rec.Id)) return Fail<PrescriptionDto>(ErrorCodes.InvalidState);
            patientId = rec.PatientId;
        }
        else
        {
            if (r.PatientId is not int requestedPatientId || requestedPatientId <= 0)
                return Fail<PrescriptionDto>(ErrorCodes.Invalid, "Patient is required.");
            var hasRelationship = _s.Appointments.Any(a => a.DoctorId == doctorId && a.PatientId == requestedPatientId);
            if (!hasRelationship) return Fail<PrescriptionDto>(ErrorCodes.NotAllowed);
            patientId = requestedPatientId;
        }

        var doctor = _s.Doctors.FirstOrDefault(d => d.Id == doctorId);
        var patient = _s.Patients.FirstOrDefault(x => x.Id == patientId);
        if (doctor is null || patient is null) return Fail<PrescriptionDto>(ErrorCodes.NotFound);

        var diagnosis = !string.IsNullOrWhiteSpace(r.Diagnosis)
            ? r.Diagnosis.Trim()
            : !string.IsNullOrWhiteSpace(rec?.Diagnosis) ? rec!.Diagnosis : "General prescription";

        var id = _s.NextId++;
        var p = new PrescriptionDto(id, "RX-" + (10000 + id), rec?.Id, DateTime.UtcNow, r.ValidDays, r.Notes,
            doctor.FullName, patient.FullName, diagnosis, r.Items, patientId, doctorId);
        _s.Prescriptions.Add(p);
        return Ok(p);
    }

    public Task<IReadOnlyList<PrescriptionDto>> GetForPatientAsync(int patientId, CancellationToken ct = default)
    {
        var ids = _s.Records.Where(r => r.PatientId == patientId).Select(r => r.Id).ToHashSet();
        return Task.FromResult<IReadOnlyList<PrescriptionDto>>(_s.Prescriptions
            .Where(p => p.PatientId == patientId || (p.MedicalRecordId is int rid && ids.Contains(rid)))
            .OrderByDescending(p => p.IssuedAtUtc).ToList());
    }

    public Task<ServiceResult<PrescriptionDto>> GetPrintDataAsync(int prescriptionId, CancellationToken ct = default)
    {
        var p = _s.Prescriptions.FirstOrDefault(x => x.Id == prescriptionId);
        return p is null ? Fail<PrescriptionDto>(ErrorCodes.NotFound) : Ok(p);
    }
}

public class LocalFileStorage : IFileStorage
{
    private readonly string _root;
    public LocalFileStorage(string root) { _root = root; Directory.CreateDirectory(_root); }
    private string PathFor(string key) => Path.Combine(_root, Path.GetFileName(key));   // GetFileName blocks path traversal
    public async Task SaveAsync(string key, Stream content, CancellationToken ct = default)
    {
        await using var fs = File.Create(PathFor(key));
        await content.CopyToAsync(fs, ct);
    }
    public Task<Stream> OpenReadAsync(string key, CancellationToken ct = default) => Task.FromResult<Stream>(File.OpenRead(PathFor(key)));
    public Task DeleteAsync(string key, CancellationToken ct = default) { File.Delete(PathFor(key)); return Task.CompletedTask; }
}
