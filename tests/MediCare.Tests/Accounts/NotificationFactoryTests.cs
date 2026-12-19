using MediCare.Data.Enums;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Tests.Accounts;

public class NotificationFactoryTests
{
    private readonly NotificationFactory _factory = new();

    [Fact]
    public void Appointment_notification_contains_type_title_body_and_link()
    {
        var appointment = new AppointmentDto(14, "MC-000014", 2, "Dr. Salma", "Cardiology", 3, "Test Patient",
            new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 5, 10, 30, 0, DateTimeKind.Utc),
            AppointmentStatus.Confirmed, AppointmentType.Consultation, "Follow up", 450m);

        var result = _factory.ForAppointment(NotificationType.AppointmentConfirmed, appointment, "patient-1");

        Assert.Equal("patient-1", result.UserId);
        Assert.Equal(NotificationType.AppointmentConfirmed, result.Type);
        Assert.Equal("Appointment confirmed", result.Title);
        Assert.Contains("Dr. Salma", result.Body);
        Assert.Equal("/Appointments/Details/14", result.Link);
    }

    [Fact]
    public void Prescription_notification_links_to_printable_prescription()
    {
        var prescription = new PrescriptionDto(8, "RX-008", 5, DateTime.UtcNow, 30, null,
            "Dr. Salma", "Test Patient", "Seasonal allergy", Array.Empty<PrescriptionItemDto>());

        var result = _factory.ForPrescription(prescription, "patient-1");

        Assert.Equal(NotificationType.PrescriptionReady, result.Type);
        Assert.Equal("Prescription ready", result.Title);
        Assert.Contains("Seasonal allergy", result.Body);
        Assert.Equal("/Prescriptions/Print/8", result.Link);
    }

    [Fact]
    public void Appointment_body_shows_clinic_time_label_and_booking_reference()
    {
        var appointment = new AppointmentDto(14, "MC-000014", 2, "Dr. Salma", "Cardiology", 3, "Test Patient",
            new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 5, 10, 30, 0, DateTimeKind.Utc),
            AppointmentStatus.Confirmed, AppointmentType.Consultation, null, 450m);

        var result = _factory.ForAppointment(NotificationType.AppointmentReminder, appointment, "patient-1");

        Assert.Equal("Appointment reminder", result.Title);
        Assert.Contains("Cairo time", result.Body);
        Assert.Contains("MC-000014", result.Body);
        Assert.DoesNotContain("UTC", result.Body);
    }

    [Fact]
    public void Missing_recipient_is_rejected()
    {
        var appointment = new AppointmentDto(1, "MC-000001", 2, "Dr. Salma", "Cardiology", 3, "Test Patient",
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(30), AppointmentStatus.Pending, AppointmentType.Consultation, null, 450m);
        Assert.Throws<ArgumentException>(() => _factory.ForAppointment(NotificationType.AppointmentBooked, appointment, " "));
    }

    [Theory]
    [InlineData(NotificationType.ConsultationPatientWaiting, "Patient is waiting in the video room", "Test Patient")]
    [InlineData(NotificationType.ConsultationDoctorWaiting, "Doctor is waiting in the video room", "Dr. Salma")]
    public void Consultation_waiting_notification_links_to_video_room_and_shows_clinic_time(
        NotificationType type, string expectedTitle, string expectedName)
    {
        var appointment = new AppointmentDto(14, "MC-000014", 2, "Dr. Salma", "Cardiology", 3, "Test Patient",
            new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 5, 10, 30, 0, DateTimeKind.Utc),
            AppointmentStatus.Confirmed, AppointmentType.Consultation, null, 450m, MediCare.Data.Enums.ConsultationMode.Online);

        var result = _factory.ForConsultationWaiting(type, appointment, "recipient-1");

        Assert.Equal("recipient-1", result.UserId);
        Assert.Equal(type, result.Type);
        Assert.Equal(expectedTitle, result.Title);
        Assert.Contains(expectedName, result.Body);
        Assert.Contains("MC-000014", result.Body);
        Assert.Contains("Cairo time", result.Body);
        Assert.Equal("/Consultations/Room/14", result.Link);
    }

    [Fact]
    public void Consultation_waiting_rejects_missing_recipient_and_other_notification_types()
    {
        var appointment = new AppointmentDto(14, "MC-000014", 2, "Dr. Salma", "Cardiology", 3, "Test Patient",
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(30), AppointmentStatus.Confirmed, AppointmentType.Consultation, null, 450m);

        Assert.Throws<ArgumentException>(() =>
            _factory.ForConsultationWaiting(NotificationType.ConsultationDoctorWaiting, appointment, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _factory.ForConsultationWaiting(NotificationType.AppointmentConfirmed, appointment, "patient-1"));
    }
}
