using MediCare.Data.Enums;

namespace MediCare.Data.Entities;

// Owner: Leqaa
public class DoctorProfile
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public string City { get; set; } = "";
    public string? Hospital { get; set; }
    public string? Bio { get; set; }
    public decimal ConsultationFee { get; set; }
    public int SlotMinutes { get; set; } = 30;
    public int? YearsExperience { get; set; }
    public string? ProfileImagePath { get; set; }
    public string? LicenseNumber { get; set; }
    public DoctorStatus Status { get; set; } = DoctorStatus.Pending;   // Pending / Approved / Rejected / Suspended
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<DoctorSpecialization> DoctorSpecializations { get; set; } = new List<DoctorSpecialization>();
    public ICollection<WorkingHours> WorkingHours { get; set; } = new List<WorkingHours>();
    public ICollection<DoctorVacation> Vacations { get; set; } = new List<DoctorVacation>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}

public class DoctorSpecialization
{
    public int DoctorId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public int SpecializationId { get; set; }
    public Specialization Specialization { get; set; } = null!;
    public bool IsPrimary { get; set; } = true;
}

public class WorkingHours
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public DayOfWeek Day { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public bool IsOff { get; set; }
}

public class DoctorVacation
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
}

public class MedicalRecord
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public int DoctorId { get; set; }
    public int PatientId { get; set; }
    public string? Symptoms { get; set; }
    public string Diagnosis { get; set; } = "";
    public string? TreatmentNotes { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<MedicalDocument> Documents { get; set; } = new List<MedicalDocument>();
    public Prescription? Prescription { get; set; }
}

public class MedicalDocument
{
    public int Id { get; set; }
    public int MedicalRecordId { get; set; }
    public MedicalRecord MedicalRecord { get; set; } = null!;
    public string FileName { get; set; } = "";        // original name, display only
    public string StorageKey { get; set; } = "";      // generated key, never the original name
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Prescription
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    // Optional: a prescription can be issued directly for a patient without a visit record.
    public int? MedicalRecordId { get; set; }
    public MedicalRecord? MedicalRecord { get; set; }
    public int DoctorId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public int PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;
    public string? Diagnosis { get; set; }
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
    public int ValidDays { get; set; } = 30;
    public string? Notes { get; set; }
    public ICollection<PrescriptionItem> Items { get; set; } = new List<PrescriptionItem>();
}

public class PrescriptionItem
{
    public int Id { get; set; }
    public int PrescriptionId { get; set; }
    public Prescription Prescription { get; set; } = null!;
    public string Medication { get; set; } = "";
    public string Dosage { get; set; } = "";
    public string Frequency { get; set; } = "";
    public int DurationDays { get; set; }
}
