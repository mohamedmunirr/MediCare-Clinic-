using System.Security.Claims;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;

namespace MediCare.Tests.Booking;

// The video room page and the SignalR video hub share this authorization rule.
public class VideoRoomPolicyTests
{
    private static AppointmentDto Appointment(ConsultationMode mode, AppointmentStatus status, int doctorId = 1, int patientId = 1) =>
        new(10, "MC-10010", doctorId, "Dr. Salma Hassan", "Cardiology", patientId, "Ahmed Mansour",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(1).AddMinutes(30), status, AppointmentType.Consultation, null, 450m, mode);

    private static ClaimsPrincipal User(string role, string? userId = null, int? patientId = null, int? doctorId = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId ?? "u1"), new(ClaimTypes.Role, role) };
        if (patientId is int pid) claims.Add(new Claim("patient_id", pid.ToString()));
        if (doctorId is int did) claims.Add(new Claim("doctor_id", did.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    [Fact]
    public void Appointment_patient_and_doctor_may_join_an_active_online_consultation()
    {
        var a = Appointment(ConsultationMode.Online, AppointmentStatus.Confirmed);

        var patient = VideoRoomPolicy.Authorize(a, User(Roles.Patient, patientId: 1));
        Assert.True(patient.CanJoin);
        Assert.Equal(Roles.Patient, patient.Role);
        Assert.Equal("Ahmed Mansour", patient.SelfName);
        Assert.Equal("Dr. Salma Hassan", patient.OtherName);

        var doctor = VideoRoomPolicy.Authorize(a, User(Roles.Doctor, doctorId: 1));
        Assert.True(doctor.CanJoin);
        Assert.Equal(Roles.Doctor, doctor.Role);
        Assert.Equal("Dr. Salma Hassan", doctor.SelfName);
        Assert.Equal("Ahmed Mansour", doctor.OtherName);
    }

    [Fact]
    public void Another_patient_doctor_or_role_is_not_an_owner()
    {
        var a = Appointment(ConsultationMode.Online, AppointmentStatus.Confirmed);
        Assert.False(VideoRoomPolicy.Authorize(a, User(Roles.Patient, patientId: 2)).IsOwner);
        Assert.False(VideoRoomPolicy.Authorize(a, User(Roles.Doctor, doctorId: 2)).IsOwner);
        Assert.False(VideoRoomPolicy.Authorize(a, User(Roles.Admin, patientId: 1, doctorId: 1)).IsOwner);
        // A patient_id claim alone does not make a doctor the patient, and vice versa.
        Assert.False(VideoRoomPolicy.Authorize(a, User(Roles.Doctor, patientId: 1)).IsOwner);
        Assert.False(VideoRoomPolicy.Authorize(a, User(Roles.Patient, doctorId: 1)).IsOwner);
    }

    [Theory]
    [InlineData(ConsultationMode.InPerson, AppointmentStatus.Pending)]
    [InlineData(ConsultationMode.InPerson, AppointmentStatus.Confirmed)]
    [InlineData(ConsultationMode.Online, AppointmentStatus.Completed)]
    [InlineData(ConsultationMode.Online, AppointmentStatus.Cancelled)]
    [InlineData(ConsultationMode.Online, AppointmentStatus.Rejected)]
    public void In_person_or_closed_consultations_cannot_be_joined(ConsultationMode mode, AppointmentStatus status)
    {
        var a = Appointment(mode, status);
        var decision = VideoRoomPolicy.Authorize(a, User(Roles.Patient, patientId: 1));
        Assert.True(decision.IsOwner);
        Assert.False(decision.CanJoin);
        Assert.NotNull(decision.DenialReason);
    }

    [Theory]
    [InlineData(AppointmentStatus.Pending)]
    [InlineData(AppointmentStatus.Confirmed)]
    public void Active_online_consultations_can_be_joined_by_the_patient(AppointmentStatus status)
    {
        var a = Appointment(ConsultationMode.Online, status);
        Assert.True(VideoRoomPolicy.IsActiveOnlineConsultation(a));
        Assert.True(VideoRoomPolicy.Authorize(a, User(Roles.Patient, patientId: 1)).CanJoin);
    }

    [Fact]
    public void Pending_online_consultation_requires_doctor_confirmation_before_the_doctor_can_join()
    {
        var pending = Appointment(ConsultationMode.Online, AppointmentStatus.Pending);

        var doctorPending = VideoRoomPolicy.Authorize(pending, User(Roles.Doctor, doctorId: 1));
        Assert.True(doctorPending.IsOwner);
        Assert.True(doctorPending.RequiresDoctorConfirmation);
        Assert.False(doctorPending.CanJoin);
        Assert.Contains("Confirm", doctorPending.DenialReason);
        Assert.False(VideoRoomPolicy.CanDoctorJoin(pending));

        var confirmed = pending with { Status = AppointmentStatus.Confirmed };
        var doctorConfirmed = VideoRoomPolicy.Authorize(confirmed, User(Roles.Doctor, doctorId: 1));
        Assert.True(doctorConfirmed.CanJoin);
        Assert.False(doctorConfirmed.RequiresDoctorConfirmation);
        Assert.True(VideoRoomPolicy.CanDoctorJoin(confirmed));
    }
}
