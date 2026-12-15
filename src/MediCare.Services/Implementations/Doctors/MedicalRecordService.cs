using Microsoft.EntityFrameworkCore;
using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Implementations.Doctors;

public class MedicalRecordService : IMedicalRecordService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFileStorage _fileStorage;

    private const long MaxFileSize = 10 * 1024 * 1024;

    public MedicalRecordService(
        IUnitOfWork unitOfWork,
        IFileStorage fileStorage)
    {
        _unitOfWork = unitOfWork;
        _fileStorage = fileStorage;
    }

    public async Task<ServiceResult<MedicalRecordDto>> CreateAsync(
        int doctorId,
        CreateMedicalRecordRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Diagnosis))
            return ServiceResult<MedicalRecordDto>.Fail(ErrorCodes.Invalid);

        var appointment = await _unitOfWork.Appointments.Query()
            .FirstOrDefaultAsync(
                x => x.Id == request.AppointmentId &&
                     x.DoctorId == doctorId,
                ct);

        if (appointment is null)
            return ServiceResult<MedicalRecordDto>.Fail(ErrorCodes.NotFound);

        if (appointment.Status != AppointmentStatus.Completed)
            return ServiceResult<MedicalRecordDto>.Fail(ErrorCodes.InvalidState);

        var existing = await _unitOfWork.MedicalRecords
            .GetByAppointmentAsync(request.AppointmentId, ct);

        if (existing is not null)
            return ServiceResult<MedicalRecordDto>.Fail(ErrorCodes.InvalidState);

        var record = new MedicalRecord
        {
            AppointmentId = appointment.Id,
            DoctorId = doctorId,
            PatientId = appointment.PatientId,
            Symptoms = request.Symptoms,
            Diagnosis = request.Diagnosis.Trim(),
            TreatmentNotes = request.TreatmentNotes,
            CreatedAtUtc = DateTime.UtcNow
        };

        await _unitOfWork.MedicalRecords.AddAsync(record, ct);
        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult<MedicalRecordDto>.Ok(MapToDto(record));
    }

    public async Task<IReadOnlyList<MedicalRecordDto>> GetByPatientAsync(
        int patientId,
        CancellationToken ct = default)
    {
        var records = await _unitOfWork.MedicalRecords
            .GetByPatientAsync(patientId, ct);

        return records.Select(MapToDto).ToList();
    }

    public async Task<ServiceResult<IReadOnlyList<MedicalRecordDto>>> GetForDoctorAsync(
        int doctorId,
        int patientId,
        CancellationToken ct = default)
    {
        var records = await _unitOfWork.MedicalRecords.Query()
            .Include(x => x.Documents)
            .Where(x => x.DoctorId == doctorId &&
                        x.PatientId == patientId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(ct);

        return ServiceResult<IReadOnlyList<MedicalRecordDto>>
            .Ok(records.Select(MapToDto).ToList());
    }

    public async Task<ServiceResult<DocumentDto>> AddDocumentAsync(
        int doctorId,
        int recordId,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName) ||
            content is null ||
            !content.CanRead)
        {
            return ServiceResult<DocumentDto>.Fail(ErrorCodes.InvalidFile);
        }

        var allowedTypes = new[]
        {
            "application/pdf",
            "image/jpeg",
            "image/png"
        };

        if (!allowedTypes.Contains(contentType))
            return ServiceResult<DocumentDto>.Fail(ErrorCodes.InvalidFile);

        var record = await _unitOfWork.MedicalRecords.Query()
            .FirstOrDefaultAsync(
                x => x.Id == recordId &&
                     x.DoctorId == doctorId,
                ct);

        if (record is null)
            return ServiceResult<DocumentDto>.Fail(ErrorCodes.NotFound);

        using var memory = new MemoryStream();

        var buffer = new byte[81920];
        int bytesRead;

        while ((bytesRead = await content.ReadAsync(buffer, ct)) > 0)
        {
            if (memory.Length + bytesRead > MaxFileSize)
                return ServiceResult<DocumentDto>.Fail(ErrorCodes.InvalidFile);

            await memory.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
        }

        if (memory.Length == 0)
            return ServiceResult<DocumentDto>.Fail(ErrorCodes.InvalidFile);

        var safeFileName = Path.GetFileName(fileName);
        var extension = Path.GetExtension(safeFileName);

        var key = Guid.NewGuid().ToString("N") + extension;

        memory.Position = 0;

        await _fileStorage.SaveAsync(key, memory, ct);

        var document = new MedicalDocument
        {
            MedicalRecordId = recordId,
            FileName = safeFileName,
            StorageKey = key,
            ContentType = contentType,
            SizeBytes = memory.Length,
            UploadedAtUtc = DateTime.UtcNow
        };

        try
        {
            await _unitOfWork.Repository<MedicalDocument>()
                .AddAsync(document, ct);

            await _unitOfWork.CompleteAsync(ct);
        }
        catch
        {
            await _fileStorage.DeleteAsync(key, ct);
            throw;
        }

        return ServiceResult<DocumentDto>.Ok(
            new DocumentDto(
                document.Id,
                document.FileName,
                document.ContentType,
                document.SizeBytes));
    }

    public async Task<ServiceResult<DocumentContentDto>> GetDocumentAsync(
        int documentId,
        CancellationToken ct = default)
    {
        var document = await _unitOfWork.Repository<MedicalDocument>()
            .Query()
            .FirstOrDefaultAsync(x => x.Id == documentId, ct);

        if (document is null)
            return ServiceResult<DocumentContentDto>.Fail(ErrorCodes.NotFound);

        var stream = await _fileStorage.OpenReadAsync(
            document.StorageKey, ct);

        return ServiceResult<DocumentContentDto>.Ok(
            new DocumentContentDto(
                stream,
                document.FileName,
                document.ContentType));
    }

    private static MedicalRecordDto MapToDto(MedicalRecord record)
    {
        var documents = record.Documents
            .Select(x => new DocumentDto(
                x.Id,
                x.FileName,
                x.ContentType,
                x.SizeBytes))
            .ToList();

        return new MedicalRecordDto(
            record.Id,
            record.AppointmentId,
            record.DoctorId,
            record.PatientId,
            record.Symptoms,
            record.Diagnosis,
            record.TreatmentNotes,
            record.CreatedAtUtc,
            documents);
    }
}