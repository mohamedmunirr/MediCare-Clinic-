using MediCare.Data.Entities;
using MediCare.Data.Seed;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Services.Implementations.Doctors;
using MediCare.Tests.Helpers;

namespace MediCare.Tests.Doctors;

// Prescriptions can be tied to a visit record or issued directly for one of the doctor's patients.
public class PrescriptionServiceTests
{
    private static readonly PrescriptionItemDto[] Items =
    {
        new("Atorvastatin", "20 mg", "Once daily", 30)
    };

    [Fact]
    public async Task Standalone_prescription_stores_direct_doctor_and_patient_ownership()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var service = new PrescriptionService(db.Uow);

        var result = await service.CreateAsync(1, new CreatePrescriptionRequest(
            MedicalRecordId: null,
            Notes: "Take at night.",
            ValidDays: 30,
            Items: Items,
            PatientId: 1,
            Diagnosis: "High cholesterol"));

        Assert.True(result.Success, result.ErrorCode);
        var prescription = result.Data!;
        Assert.Null(prescription.MedicalRecordId);
        Assert.Equal(1, prescription.DoctorId);
        Assert.Equal(1, prescription.PatientId);
        Assert.Equal("High cholesterol", prescription.Diagnosis);
        Assert.Equal("Dr. Salma Hassan", prescription.DoctorName);
        Assert.Equal("Ahmed Mansour", prescription.PatientName);
        Assert.Single(prescription.Items);

        var history = await service.GetForPatientAsync(1);
        Assert.Contains(history, p => p.Id == prescription.Id && p.MedicalRecordId is null);

        var print = await service.GetPrintDataAsync(prescription.Id);
        Assert.True(print.Success, print.ErrorCode);
        Assert.Equal("High cholesterol", print.Data!.Diagnosis);
        Assert.Equal(1, print.Data.DoctorId);
        Assert.Equal(1, print.Data.PatientId);
    }

    [Fact]
    public async Task Standalone_prescription_defaults_the_diagnosis_when_it_is_not_supplied()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var service = new PrescriptionService(db.Uow);

        var result = await service.CreateAsync(1, new CreatePrescriptionRequest(
            MedicalRecordId: null,
            Notes: null,
            ValidDays: 14,
            Items: Items,
            PatientId: 2));

        Assert.True(result.Success, result.ErrorCode);
        Assert.Equal("General prescription", result.Data!.Diagnosis);
        Assert.Equal(2, result.Data.PatientId);
    }

    [Fact]
    public async Task Standalone_prescription_requires_a_patient_the_doctor_has_seen()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var service = new PrescriptionService(db.Uow);

        var missingPatient = await service.CreateAsync(1, new CreatePrescriptionRequest(
            null, null, 30, Items));
        Assert.False(missingPatient.Success);
        Assert.Equal(ErrorCodes.Invalid, missingPatient.ErrorCode);

        // Patient 6 has only ever booked with doctor 5.
        var noRelationship = await service.CreateAsync(1, new CreatePrescriptionRequest(
            null, null, 30, Items, PatientId: 6));
        Assert.False(noRelationship.Success);
        Assert.Equal(ErrorCodes.NotAllowed, noRelationship.ErrorCode);
    }

    [Fact]
    public async Task Visit_linked_prescription_keeps_the_record_diagnosis_and_one_per_record_rule()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var service = new PrescriptionService(db.Uow);

        var record = new MedicalRecord
        {
            AppointmentId = 8,
            DoctorId = 1,
            PatientId = 1,
            Symptoms = "Headaches",
            Diagnosis = "Tension headache",
            TreatmentNotes = "Rest and hydration",
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Db.MedicalRecords.Add(record);
        await db.Db.SaveChangesAsync();

        var created = await service.CreateAsync(1, new CreatePrescriptionRequest(
            record.Id, null, 30, Items));
        Assert.True(created.Success, created.ErrorCode);
        Assert.Equal(record.Id, created.Data!.MedicalRecordId);
        Assert.Equal("Tension headache", created.Data.Diagnosis);
        Assert.Equal(1, created.Data.PatientId);

        var duplicate = await service.CreateAsync(1, new CreatePrescriptionRequest(
            record.Id, null, 30, Items));
        Assert.False(duplicate.Success);
        Assert.Equal(ErrorCodes.InvalidState, duplicate.ErrorCode);
    }

    [Fact]
    public async Task Standalone_prescription_rejects_a_diagnosis_over_the_column_length()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var service = new PrescriptionService(db.Uow);

        var result = await service.CreateAsync(1, new CreatePrescriptionRequest(
            null, null, 30, Items, PatientId: 1, Diagnosis: new string('x', 501)));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.Invalid, result.ErrorCode);
    }
}

public class FakePrescriptionServiceTests
{
    private static readonly PrescriptionItemDto[] Items =
    {
        new("Ibuprofen", "400 mg", "Three times daily", 5)
    };

    private static FakeStore CreateStore() =>
        new(new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc));

    [Fact]
    public async Task Fake_standalone_prescription_is_saved_and_returned_for_the_patient()
    {
        var store = CreateStore();
        var service = new FakePrescriptionService(store);

        var result = await service.CreateAsync(1, new CreatePrescriptionRequest(
            null, "After food", 30, Items, PatientId: 1, Diagnosis: "Migraine"));

        Assert.True(result.Success, result.ErrorCode);
        Assert.Null(result.Data!.MedicalRecordId);
        Assert.Equal(1, result.Data.DoctorId);
        Assert.Equal(1, result.Data.PatientId);
        Assert.Equal("Dr. Salma Hassan", result.Data.DoctorName);
        Assert.Equal("Ahmed Mansour", result.Data.PatientName);

        var history = await service.GetForPatientAsync(1);
        Assert.Contains(history, p => p.Id == result.Data.Id);
    }

    [Fact]
    public async Task Fake_standalone_prescription_requires_an_existing_doctor_patient_relationship()
    {
        var service = new FakePrescriptionService(CreateStore());

        var result = await service.CreateAsync(1, new CreatePrescriptionRequest(
            null, null, 30, Items, PatientId: 6));

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotAllowed, result.ErrorCode);
    }
}
