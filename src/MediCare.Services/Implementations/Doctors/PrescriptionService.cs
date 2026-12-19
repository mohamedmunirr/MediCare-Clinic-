using Microsoft.EntityFrameworkCore;
using MediCare.Data.Entities;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Implementations.Doctors;

public class PrescriptionService : IPrescriptionService
{
    private readonly IUnitOfWork _unitOfWork;

    public PrescriptionService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<ServiceResult<PrescriptionDto>> CreateAsync(
        int doctorId,
        CreatePrescriptionRequest request,
        CancellationToken ct = default)
    {
        if (request.Items is null ||
            request.Items.Count == 0 ||
            request.ValidDays <= 0 ||
            request.Items.Any(x =>
                string.IsNullOrWhiteSpace(x.Medication) ||
                string.IsNullOrWhiteSpace(x.Dosage) ||
                string.IsNullOrWhiteSpace(x.Frequency) ||
                x.DurationDays <= 0))
        {
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.Invalid);
        }

        if (!string.IsNullOrWhiteSpace(request.Diagnosis) && request.Diagnosis.Trim().Length > 500)
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.Invalid, "Diagnosis must be 500 characters or fewer.");

        MedicalRecord? record = null;
        int patientId;

        if (request.MedicalRecordId is int recordId && recordId > 0)
        {
            record = await _unitOfWork.MedicalRecords.Query()
                .Include(r => r.Prescription)
                .FirstOrDefaultAsync(
                    r => r.Id == recordId &&
                         r.DoctorId == doctorId,
                    ct);

            if (record is null)
                return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound);

            if (record.Prescription is not null)
                return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.InvalidState);

            patientId = record.PatientId;
        }
        else
        {
            // Direct prescription without a visit record: the doctor must already know this patient
            // through at least one appointment (including past or cancelled visits).
            if (request.PatientId is not int requestedPatientId || requestedPatientId <= 0)
                return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.Invalid, "Patient is required.");

            var hasRelationship = await _unitOfWork.Appointments.Query()
                .AnyAsync(a =>
                    a.DoctorId == doctorId &&
                    a.PatientId == requestedPatientId,
                    ct);

            if (!hasRelationship)
                return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotAllowed);

            patientId = requestedPatientId;
        }

        var doctor = await _unitOfWork.Doctors.Query()
            .Include(d => d.User)
            .FirstOrDefaultAsync(d => d.Id == doctorId, ct);

        var patient = await _unitOfWork.Patients.Query()
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == patientId, ct);

        if (doctor is null || patient is null)
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound);

        var diagnosis = !string.IsNullOrWhiteSpace(request.Diagnosis)
            ? request.Diagnosis.Trim()
            : !string.IsNullOrWhiteSpace(record?.Diagnosis)
                ? record!.Diagnosis.Trim()
                : "General prescription";

        var prescription = new Prescription
        {
            Number = $"RX-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            MedicalRecordId = record?.Id,
            DoctorId = doctorId,
            PatientId = patientId,
            Diagnosis = diagnosis,
            IssuedAtUtc = DateTime.UtcNow,
            ValidDays = request.ValidDays,
            Notes = request.Notes,
            Items = request.Items.Select(x => new PrescriptionItem
            {
                Medication = x.Medication.Trim(),
                Dosage = x.Dosage.Trim(),
                Frequency = x.Frequency.Trim(),
                DurationDays = x.DurationDays
            }).ToList()
        };

        await _unitOfWork.Repository<Prescription>()
            .AddAsync(prescription, ct);

        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult<PrescriptionDto>.Ok(
            MapToDto(prescription, doctor.User.FullName, patient.User.FullName));
    }

    public async Task<IReadOnlyList<PrescriptionDto>> GetForPatientAsync(
        int patientId,
        CancellationToken ct = default)
    {
        var prescriptions = await _unitOfWork.Repository<Prescription>()
            .Query()
            .Include(p => p.Items)
            .Include(p => p.MedicalRecord)
            .Include(p => p.Doctor)
                .ThenInclude(d => d.User)
            .Include(p => p.Patient)
                .ThenInclude(p => p.User)
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.IssuedAtUtc)
            .ToListAsync(ct);

        return prescriptions
            .Select(MapToDto)
            .ToList();
    }

    public async Task<ServiceResult<PrescriptionDto>> GetPrintDataAsync(
        int prescriptionId,
        CancellationToken ct = default)
    {
        var prescription = await _unitOfWork.Repository<Prescription>()
            .Query()
            .Include(p => p.Items)
            .Include(p => p.MedicalRecord)
            .Include(p => p.Doctor)
                .ThenInclude(d => d.User)
            .Include(p => p.Patient)
                .ThenInclude(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == prescriptionId, ct);

        if (prescription is null)
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound);

        return ServiceResult<PrescriptionDto>.Ok(MapToDto(prescription));
    }

    private static PrescriptionDto MapToDto(Prescription prescription) =>
        MapToDto(prescription,
            prescription.Doctor?.User?.FullName ?? "",
            prescription.Patient?.User?.FullName ?? "");

    private static PrescriptionDto MapToDto(
        Prescription prescription,
        string doctorName,
        string patientName)
    {
        var diagnosis = !string.IsNullOrWhiteSpace(prescription.Diagnosis)
            ? prescription.Diagnosis
            : !string.IsNullOrWhiteSpace(prescription.MedicalRecord?.Diagnosis)
                ? prescription.MedicalRecord!.Diagnosis
                : "General prescription";

        return new PrescriptionDto(
            prescription.Id,
            prescription.Number,
            prescription.MedicalRecordId,
            prescription.IssuedAtUtc,
            prescription.ValidDays,
            prescription.Notes,
            doctorName,
            patientName,
            diagnosis,
            prescription.Items.Select(x => new PrescriptionItemDto(
                x.Medication,
                x.Dosage,
                x.Frequency,
                x.DurationDays
            )).ToList(),
            prescription.PatientId,
            prescription.DoctorId
        );
    }
}
