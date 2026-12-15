using MediCare.Data.Enums;

namespace MediCare.Data.Entities;

// From the database design (Payments, PaymentStatus, PaymentType). The two lookup tables are enums here,
// like AppointmentStatus, so no extra tables and no join for a three-value list.
public class Payment
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public decimal Amount { get; set; }
    public DateTime DueDateUtc { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public PaymentType Type { get; set; } = PaymentType.ConsultationFee;
}
