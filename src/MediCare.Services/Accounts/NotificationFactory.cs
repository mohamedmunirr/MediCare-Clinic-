using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Accounts;

public sealed class NotificationFactory : INotificationFactory
{
    public NotificationRequest ForAppointment(NotificationType type, AppointmentDto appointment, string recipientUserId)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (string.IsNullOrWhiteSpace(recipientUserId)) throw new ArgumentException("Recipient user id is required.", nameof(recipientUserId));

        var title = type switch
        {
            NotificationType.AppointmentBooked => "Appointment request received",
            NotificationType.AppointmentRescheduled => "Appointment rescheduled",
            NotificationType.AppointmentConfirmed => "Appointment confirmed",
            NotificationType.AppointmentRejected => "Appointment rejected",
            NotificationType.AppointmentCancelled => "Appointment cancelled",
            NotificationType.AppointmentReminder => "Appointment reminder",
            _ => "Appointment update"
        };
        // Dates are stored in UTC; users always read clinic (Cairo) time.
        var when = ClinicTime.Format(appointment.StartUtc) + " (Cairo time)";
        var body = $"{appointment.DoctorName} ({appointment.Specialty}) — {when}. Reference: {appointment.BookingReference}.";
        return new NotificationRequest(recipientUserId, type, title, body, $"/Appointments/Details/{appointment.Id}");
    }

    public NotificationRequest ForPrescription(PrescriptionDto prescription, string recipientUserId)
    {
        ArgumentNullException.ThrowIfNull(prescription);
        if (string.IsNullOrWhiteSpace(recipientUserId)) throw new ArgumentException("Recipient user id is required.", nameof(recipientUserId));
        var body = $"Prescription {prescription.Number} from {prescription.DoctorName} is ready. Diagnosis: {prescription.Diagnosis}.";
        return new NotificationRequest(recipientUserId, NotificationType.PrescriptionReady, "Prescription ready", body,
            $"/Prescriptions/Print/{prescription.Id}");
    }
}
