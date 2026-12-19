using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Natalie. Read-only patient care portal (Day 4: appointments; Day 5: medical records, prescriptions & documents).
[Authorize(Roles = Roles.Patient)]
public class MyCareController : Controller
{
    private readonly IPatientService _patients;
    private readonly IAppointmentService _appointments;
    private readonly IMedicalRecordService _records;
    private readonly IPrescriptionService _prescriptions;
    private readonly IClinicClock _clock;
    private readonly ILogger<MyCareController> _log;

    public MyCareController(
        IPatientService patients,
        IAppointmentService appointments,
        IMedicalRecordService records,
        IPrescriptionService prescriptions,
        IClinicClock clock,
        ILogger<MyCareController> log)
    {
        _patients = patients;
        _appointments = appointments;
        _records = records;
        _prescriptions = prescriptions;
        _clock = clock;
        _log = log;
    }

    [HttpGet("/MyCare")]
    public async Task<IActionResult> Index(string? scope = null, AppointmentStatus? status = null, CancellationToken ct = default)
    {
        var normalizedScope = NormalizeScope(scope);

        try
        {
            var profile = User.GetPatientId() is int patientId
                ? await _patients.GetProfileAsync(patientId, ct)
                : await _patients.GetByUserIdAsync(User.GetUserId() ?? "", ct);

            if (!profile.Success || profile.Data is null)
            {
                return View(MyCareIndexViewModel.Failed(
                    profile.ErrorCode == ErrorCodes.NotFound
                        ? "Your patient profile could not be found."
                        : ErrorMessages.For(profile),
                    normalizedScope,
                    status));
            }

            var resolvedPatientId = profile.Data.Id;
            var all = await _appointments.GetForPatientAsync(resolvedPatientId, null, ct);
            var now = _clock.UtcNow;

            var allUpcoming = all.Where(a => IsUpcoming(a, now)).OrderBy(a => a.StartUtc).ToList();
            var allPast = all.Where(a => !IsUpcoming(a, now)).OrderByDescending(a => a.StartUtc).ToList();

            var filteredUpcoming = status is AppointmentStatus st
                ? allUpcoming.Where(a => a.Status == st).ToList()
                : allUpcoming;
            var filteredPast = status is AppointmentStatus st2
                ? allPast.Where(a => a.Status == st2).ToList()
                : allPast;

            var doctorNames = all
                .GroupBy(a => a.DoctorId)
                .ToDictionary(g => g.Key, g => g.First().DoctorName);

            var (records, recordsError) = await LoadRecordsAsync(resolvedPatientId, ct);
            var (prescriptions, prescriptionsError) = await LoadPrescriptionsAsync(resolvedPatientId, ct);

            var documents = records
                .SelectMany(r => r.Documents.Select(d => new MyCareDocumentItemViewModel(
                    d.Id,
                    r.Id,
                    d.FileName,
                    d.ContentType,
                    d.SizeBytes,
                    r.Diagnosis,
                    doctorNames.TryGetValue(r.DoctorId, out var name) ? name : $"Doctor #{r.DoctorId}",
                    r.CreatedAtUtc)))
                .OrderByDescending(d => d.CreatedAtUtc)
                .ToList();

            return View(new MyCareIndexViewModel(
                profile.Data.FullName,
                filteredUpcoming,
                filteredPast,
                allUpcoming.Count,
                allPast.Count,
                all.Count(a => a.Status == AppointmentStatus.Pending),
                all.Count(a => a.Status == AppointmentStatus.Completed),
                normalizedScope,
                status)
            {
                MedicalRecords = records,
                Prescriptions = prescriptions,
                Documents = documents,
                DoctorNames = doctorNames,
                RecordsError = recordsError,
                PrescriptionsError = prescriptionsError
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load My Care portal");
            return View(MyCareIndexViewModel.Failed(ErrorMessages.Fallback, normalizedScope, status));
        }
    }

    /// <summary>
    /// Secure document download for the signed-in patient.
    /// The document must belong to one of this patient's own medical records; anything else returns 404
    /// (not 403) so other patients' document ids cannot be probed.
    /// </summary>
    [HttpGet("/MyCare/Documents/{documentId:int}")]
    public async Task<IActionResult> DownloadDocument(int documentId, CancellationToken ct = default)
    {
        try
        {
            var profile = User.GetPatientId() is int patientId
                ? await _patients.GetProfileAsync(patientId, ct)
                : await _patients.GetByUserIdAsync(User.GetUserId() ?? "", ct);

            if (!profile.Success || profile.Data is null)
                return NotFound();

            // Ownership check: the document id must appear in this patient's own records.
            var records = await _records.GetByPatientAsync(profile.Data.Id, ct);
            if (!records.Any(r => r.Documents.Any(d => d.Id == documentId)))
                return NotFound();

            var result = await _records.GetDocumentAsync(documentId, ct);
            if (!result.Success || result.Data is null)
                return NotFound();

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(result.Data.Content, result.Data.ContentType, result.Data.FileName);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (FileNotFoundException ex)
        {
            _log.LogWarning(ex, "Stored file for document {DocumentId} is missing from storage", documentId);
            return NotFound();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to download document {DocumentId}", documentId);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    private async Task<(IReadOnlyList<MedicalRecordDto> Records, string? Error)> LoadRecordsAsync(int patientId, CancellationToken ct)
    {
        try
        {
            var items = await _records.GetByPatientAsync(patientId, ct);
            return (items.OrderByDescending(r => r.CreatedAtUtc).ToList(), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load medical records for patient {PatientId}", patientId);
            return (Array.Empty<MedicalRecordDto>(), ErrorMessages.Fallback);
        }
    }

    private async Task<(IReadOnlyList<PrescriptionDto> Prescriptions, string? Error)> LoadPrescriptionsAsync(int patientId, CancellationToken ct)
    {
        try
        {
            var items = await _prescriptions.GetForPatientAsync(patientId, ct);
            return (items.OrderByDescending(p => p.IssuedAtUtc).ToList(), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load prescriptions for patient {PatientId}", patientId);
            return (Array.Empty<PrescriptionDto>(), ErrorMessages.Fallback);
        }
    }

    // Keep an ongoing visit in "Upcoming" until it ends so its Join now action stays reachable during the slot.
    private static bool IsUpcoming(AppointmentDto appointment, DateTime utcNow) =>
        appointment.EndUtc > utcNow &&
        appointment.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed;

    private static string NormalizeScope(string? scope) => scope?.Trim().ToLowerInvariant() switch
    {
        "upcoming" => "upcoming",
        "past" => "past",
        _ => "all"
    };
}