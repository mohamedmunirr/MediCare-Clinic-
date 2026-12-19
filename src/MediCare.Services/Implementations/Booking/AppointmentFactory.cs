using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Implementations.Booking;

// Factory pattern: one place that knows how each appointment type is created.
public interface IAppointmentFactory
{
    Appointment Create(BookAppointmentRequest request, DoctorProfile doctor);
}

public class AppointmentFactory : IAppointmentFactory
{
    // Fee policy per type. All 1.0 for now: change it here (for example FollowUp = 0.5m)
    // without touching the booking flow. The fee is copied into the appointment at booking time.
    private static readonly Dictionary<AppointmentType, decimal> FeeMultiplier = new()
    {
        [AppointmentType.Consultation] = 1m,
        [AppointmentType.FollowUp] = 1m,
        [AppointmentType.Emergency] = 1m
    };

    public Appointment Create(BookAppointmentRequest r, DoctorProfile doctor)
    {
        var minutes = doctor.SlotMinutes > 0 ? doctor.SlotMinutes : 30;
        return new Appointment
        {
            DoctorId = doctor.Id,
            PatientId = r.PatientId,
            StartUtc = r.StartUtc,
            EndUtc = r.StartUtc.AddMinutes(minutes),
            Type = r.Type,
            Mode = r.Mode,
            Reason = string.IsNullOrWhiteSpace(r.Reason) ? null : r.Reason.Trim(),
            Status = AppointmentStatus.Pending,
            Fee = doctor.ConsultationFee * FeeMultiplier[r.Type],
            BookingReference = BookingRef.New(),
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}
