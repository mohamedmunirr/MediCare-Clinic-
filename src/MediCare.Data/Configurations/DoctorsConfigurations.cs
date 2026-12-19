using MediCare.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediCare.Data.Configurations;

// Owner: Leqaa
public class DoctorProfileConfiguration : IEntityTypeConfiguration<DoctorProfile>
{
    public void Configure(EntityTypeBuilder<DoctorProfile> b)
    {
        b.HasKey(d => d.Id);
        b.HasIndex(d => d.UserId).IsUnique();
        b.HasOne(d => d.User).WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Property(d => d.ConsultationFee).HasPrecision(18, 2);
        b.Property(d => d.City).HasMaxLength(100).IsRequired();
        b.Property(d => d.Hospital).HasMaxLength(150);
        b.Property(d => d.Bio).HasMaxLength(2000);
        b.Property(d => d.ProfileImagePath).HasMaxLength(300);
        b.Property(d => d.LicenseNumber).HasMaxLength(50);      // IdentityAccountService checks 50 on sign-up
        b.HasIndex(d => new { d.Status, d.City });
    }
}

public class DoctorSpecializationConfiguration : IEntityTypeConfiguration<DoctorSpecialization>
{
    public void Configure(EntityTypeBuilder<DoctorSpecialization> b)
    {
        b.HasKey(x => new { x.DoctorId, x.SpecializationId });
        b.HasOne(x => x.Doctor).WithMany(d => d.DoctorSpecializations).HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Specialization).WithMany(s => s.DoctorSpecializations).HasForeignKey(x => x.SpecializationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class WorkingHoursConfiguration : IEntityTypeConfiguration<WorkingHours>
{
    public void Configure(EntityTypeBuilder<WorkingHours> b)
    {
        b.HasKey(w => w.Id);
        b.HasIndex(w => new { w.DoctorId, w.Day }).IsUnique();
        b.HasOne(w => w.Doctor).WithMany(d => d.WorkingHours).HasForeignKey(w => w.DoctorId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DoctorVacationConfiguration : IEntityTypeConfiguration<DoctorVacation>
{
    public void Configure(EntityTypeBuilder<DoctorVacation> b)
    {
        b.HasKey(v => v.Id);
        b.HasOne(v => v.Doctor).WithMany(d => d.Vacations).HasForeignKey(v => v.DoctorId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class MedicalRecordConfiguration : IEntityTypeConfiguration<MedicalRecord>
{
    public void Configure(EntityTypeBuilder<MedicalRecord> b)
    {
        b.HasKey(r => r.Id);
        b.HasIndex(r => r.AppointmentId).IsUnique();
        b.HasOne(r => r.Appointment).WithOne(a => a.MedicalRecord).HasForeignKey<MedicalRecord>(r => r.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        // DoctorId and PatientId were plain ints with no constraint. Restrict: a record must never vanish with its doctor or patient.
        b.HasOne<DoctorProfile>().WithMany().HasForeignKey(r => r.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PatientProfile>().WithMany().HasForeignKey(r => r.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Diagnosis).HasMaxLength(500).IsRequired();
        b.Property(r => r.Symptoms).HasMaxLength(2000);
        b.Property(r => r.TreatmentNotes).HasMaxLength(4000);
        b.HasIndex(r => new { r.PatientId, r.CreatedAtUtc });
    }
}

public class MedicalDocumentConfiguration : IEntityTypeConfiguration<MedicalDocument>
{
    public void Configure(EntityTypeBuilder<MedicalDocument> b)
    {
        b.HasKey(d => d.Id);
        b.HasOne(d => d.MedicalRecord).WithMany(r => r.Documents).HasForeignKey(d => d.MedicalRecordId).OnDelete(DeleteBehavior.Cascade);
        b.Property(d => d.FileName).HasMaxLength(260).IsRequired();
        b.Property(d => d.StorageKey).HasMaxLength(100).IsRequired();
        b.Property(d => d.ContentType).HasMaxLength(100);
    }
}

public class PrescriptionConfiguration : IEntityTypeConfiguration<Prescription>
{
    public void Configure(EntityTypeBuilder<Prescription> b)
    {
        b.HasKey(p => p.Id);
        b.Property(p => p.Number).HasMaxLength(20).IsRequired();
        b.Property(p => p.Diagnosis).HasMaxLength(500);
        b.Property(p => p.Notes).HasMaxLength(2000);
        b.HasIndex(p => p.Number).IsUnique();
        // Optional one-to-one with a visit record. A filtered unique index keeps standalone prescriptions
        // (MedicalRecordId IS NULL) from colliding while still allowing at most one prescription per record.
        b.HasIndex(p => p.MedicalRecordId).IsUnique().HasFilter("[MedicalRecordId] IS NOT NULL");
        b.HasOne(p => p.MedicalRecord).WithOne(r => r.Prescription).HasForeignKey<Prescription>(p => p.MedicalRecordId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(p => p.Doctor).WithMany().HasForeignKey(p => p.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Patient).WithMany().HasForeignKey(p => p.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(p => new { p.PatientId, p.IssuedAtUtc });
    }
}

public class PrescriptionItemConfiguration : IEntityTypeConfiguration<PrescriptionItem>
{
    public void Configure(EntityTypeBuilder<PrescriptionItem> b)
    {
        b.HasKey(i => i.Id);
        b.HasOne(i => i.Prescription).WithMany(p => p.Items).HasForeignKey(i => i.PrescriptionId).OnDelete(DeleteBehavior.Cascade);
        b.Property(i => i.Medication).HasMaxLength(200).IsRequired();
        b.Property(i => i.Dosage).HasMaxLength(100).IsRequired();
        b.Property(i => i.Frequency).HasMaxLength(100).IsRequired();
    }
}
