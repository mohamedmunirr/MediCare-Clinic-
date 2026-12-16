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

        var record = await _unitOfWork.MedicalRecords.Query()
            .Include(r => r.Appointment)
                .ThenInclude(a => a.Doctor)
                    .ThenInclude(d => d.User)
            .Include(r => r.Appointment)
                .ThenInclude(a => a.Patient)
                    .ThenInclude(p => p.User)
            .Include(r => r.Prescription)
            .FirstOrDefaultAsync(
                r => r.Id == request.MedicalRecordId &&
                     r.DoctorId == doctorId,
                ct);

        if (record is null)
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound);

        if (record.Prescription is not null)
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.InvalidState);

        var prescription = new Prescription
        {
            Number = $"RX-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            MedicalRecordId = record.Id,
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
            MapToDto(prescription, record));
    }

    public async Task<IReadOnlyList<PrescriptionDto>> GetForPatientAsync(
        int patientId,
        CancellationToken ct = default)
    {
        var prescriptions = await _unitOfWork.Repository<Prescription>()
            .Query()
            .Include(p => p.Items)
            .Include(p => p.MedicalRecord)
                .ThenInclude(r => r.Appointment)
                    .ThenInclude(a => a.Doctor)
                        .ThenInclude(d => d.User)
            .Include(p => p.MedicalRecord)
                .ThenInclude(r => r.Appointment)
                    .ThenInclude(a => a.Patient)
                        .ThenInclude(p => p.User)
            .Where(p => p.MedicalRecord.PatientId == patientId)
            .OrderByDescending(p => p.IssuedAtUtc)
            .ToListAsync(ct);

        return prescriptions
            .Select(p => MapToDto(p, p.MedicalRecord))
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
                .ThenInclude(r => r.Appointment)
                    .ThenInclude(a => a.Doctor)
                        .ThenInclude(d => d.User)
            .Include(p => p.MedicalRecord)
                .ThenInclude(r => r.Appointment)
                    .ThenInclude(a => a.Patient)
                        .ThenInclude(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == prescriptionId, ct);

        if (prescription is null)
            return ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound);

        return ServiceResult<PrescriptionDto>.Ok(
            MapToDto(prescription, prescription.MedicalRecord));
    }

    private static PrescriptionDto MapToDto(
        Prescription prescription,
        MedicalRecord record)
    {
        var appointment = record.Appointment;

        return new PrescriptionDto(
            prescription.Id,
            prescription.Number,
            record.Id,
            prescription.IssuedAtUtc,
            prescription.ValidDays,
            prescription.Notes,
            appointment.Doctor.User.FullName,
            appointment.Patient.User.FullName,
            record.Diagnosis,
            prescription.Items.Select(x => new PrescriptionItemDto(
                x.Medication,
                x.Dosage,
                x.Frequency,
                x.DurationDays
            )).ToList()
        );
    }
}