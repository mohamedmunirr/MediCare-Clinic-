using MediCare.Data.Enums;

namespace MediCare.Data.Entities;

// Owner: Mohamed
public class Appointment
{
    public int Id { get; set; }
    public string BookingReference { get; set; } = "";
    public int DoctorId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public int PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;
    public AppointmentType Type { get; set; } = AppointmentType.Consultation;
    public ConsultationMode Mode { get; set; } = ConsultationMode.InPerson;   // InPerson (offline) or Online (video)
    public string? Reason { get; set; }
    public decimal Fee { get; set; }                       // snapshot at booking time
    public DateTime? ReminderSentAtUtc { get; set; }
    public string? CancelReason { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public MedicalRecord? MedicalRecord { get; set; }
}
