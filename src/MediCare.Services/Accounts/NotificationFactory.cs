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
        var mode = appointment.Mode == ConsultationMode.Online ? " Online video consultation." : "";
        var body = $"{appointment.DoctorName} ({appointment.Specialty}) — {when}. Reference: {appointment.BookingReference}.{mode}";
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

    public NotificationRequest ForConsultationWaiting(NotificationType type, AppointmentDto appointment, string recipientUserId)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (string.IsNullOrWhiteSpace(recipientUserId)) throw new ArgumentException("Recipient user id is required.", nameof(recipientUserId));

        // Dates are stored in UTC; users always read clinic (Cairo) time.
        var when = ClinicTime.Format(appointment.StartUtc) + " (Cairo time)";
        var (title, body) = type switch
        {
            NotificationType.ConsultationPatientWaiting => (
                "Patient is waiting in the video room",
                $"{appointment.PatientName} has joined the online consultation room for the appointment at {when}. Reference: {appointment.BookingReference}. Join now."),
            NotificationType.ConsultationDoctorWaiting => (
                "Doctor is waiting in the video room",
                $"{appointment.DoctorName} has joined the online consultation room for your appointment at {when}. Reference: {appointment.BookingReference}. Join now."),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a consultation waiting notification type.")
        };
        return new NotificationRequest(recipientUserId, type, title, body, $"/Consultations/Room/{appointment.Id}");
    }
}
