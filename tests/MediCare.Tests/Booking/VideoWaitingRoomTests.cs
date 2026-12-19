using MediCare.Services.Contracts.Common;
using MediCare.Web.Hubs;

namespace MediCare.Tests.Booking;

// Waiting-room rules for the SignalR video hub: the doctor hosts and admits, patients wait until admitted,
// and WebRTC signaling is only possible between admitted participants of the same appointment.
public class VideoWaitingRoomTests
{
    private const int AppointmentId = 42;

    [Fact]
    public void Doctor_is_admitted_on_join_and_sees_who_is_waiting()
    {
        var rooms = new VideoRoomRegistry();

        var patient = rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        Assert.True(patient.Joined);
        Assert.False(patient.Admitted);
        Assert.Empty(patient.Peers);
        Assert.Empty(patient.Waiting);
        Assert.False(patient.DoctorInRoom);

        var doctor = rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        Assert.True(doctor.Joined);
        Assert.True(doctor.Admitted);
        Assert.True(doctor.DoctorInRoom);
        Assert.Empty(doctor.Peers);
        Assert.Single(doctor.Waiting);
        Assert.Equal("conn-patient", doctor.Waiting[0].ConnectionId);
        Assert.Equal("Lisa Holloway", doctor.Waiting[0].DisplayName);
        Assert.False(rooms.GetMember("conn-patient")!.Admitted);
        Assert.False(rooms.CanSignal("conn-patient", "conn-doctor", AppointmentId));
        Assert.False(rooms.CanSignal("conn-doctor", "conn-patient", AppointmentId));
    }

    [Fact]
    public void Only_the_appointment_doctor_can_admit_a_waiting_patient()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");

        var patientSelfAdmit = rooms.Admit(AppointmentId, "conn-patient", "conn-patient");
        Assert.False(patientSelfAdmit.Success);
        Assert.Contains("Only the doctor", patientSelfAdmit.Error);

        var wrongAppointment = rooms.Admit(AppointmentId + 1, "conn-doctor", "conn-patient");
        Assert.False(wrongAppointment.Success);

        var missingTarget = rooms.Admit(AppointmentId, "conn-doctor", "conn-nobody");
        Assert.False(missingTarget.Success);

        var otherDoctorJoin = rooms.Join(AppointmentId, "conn-other-doctor", Roles.Doctor, "Dr. Other");
        Assert.True(otherDoctorJoin.Admitted);
        Assert.False(rooms.GetMember("conn-patient")!.Admitted);
    }

    [Fact]
    public void Doctor_admission_moves_the_patient_from_waiting_room_into_the_call()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");

        var outcome = rooms.Admit(AppointmentId, "conn-doctor", "conn-patient");
        Assert.True(outcome.Success);
        Assert.Null(outcome.Error);
        Assert.NotNull(outcome.AdmittedPatient);
        Assert.Equal("conn-patient", outcome.AdmittedPatient!.ConnectionId);
        Assert.True(outcome.AdmittedPatient.Admitted);
        Assert.Contains(outcome.Peers, p => p.ConnectionId == "conn-doctor");
        Assert.Contains(outcome.Doctors, d => d.ConnectionId == "conn-doctor");
        Assert.Empty(outcome.Waiting);
        Assert.Empty(rooms.GetWaitingPatients(AppointmentId));
        Assert.True(rooms.GetMember("conn-patient")!.Admitted);
        Assert.True(rooms.CanSignal("conn-patient", "conn-doctor", AppointmentId));
        Assert.True(rooms.CanSignal("conn-doctor", "conn-patient", AppointmentId));

        var again = rooms.Admit(AppointmentId, "conn-doctor", "conn-patient");
        Assert.False(again.Success);
        Assert.Contains("already", again.Error);
    }

    [Fact]
    public void Doctor_joining_an_already_admitted_patient_returns_them_as_a_peer_not_as_waiting()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        Assert.True(rooms.Admit(AppointmentId, "conn-doctor", "conn-patient").Success);

        // The doctor refreshes / reconnects with a new connection.
        var doctor = rooms.Join(AppointmentId, "conn-doctor-2", Roles.Doctor, "Dr. Salma Hassan");
        Assert.True(doctor.Admitted);
        Assert.Empty(doctor.Waiting);
        Assert.Contains(doctor.Peers, p => p.ConnectionId == "conn-patient");
    }

    [Fact]
    public void Waiting_patient_leaving_removes_them_from_the_doctor_waiting_list()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");

        var left = rooms.Leave("conn-patient");
        Assert.True(left.Removed);
        Assert.False(left.WasAdmitted);
        Assert.Empty(left.WaitingPatients);
        Assert.Single(left.RemainingDoctors);
        Assert.True(left.DoctorStillInRoom);
        Assert.Empty(rooms.GetWaitingPatients(AppointmentId));
        Assert.False(rooms.CanSignal("conn-patient", "conn-doctor", AppointmentId));
    }

    [Fact]
    public void Doctor_leaving_keeps_the_patient_in_the_waiting_room_for_after_the_doctor_rejoins()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");

        var doctorLeft = rooms.Leave("conn-doctor");
        Assert.True(doctorLeft.Removed);
        Assert.True(doctorLeft.WasAdmitted);
        Assert.False(doctorLeft.DoctorStillInRoom);
        Assert.Single(doctorLeft.WaitingPatients);
        Assert.False(rooms.GetMember("conn-patient")!.Admitted);

        var doctor = rooms.Join(AppointmentId, "conn-doctor-2", Roles.Doctor, "Dr. Salma Hassan");
        Assert.Single(doctor.Waiting);
        var admitted = rooms.Admit(AppointmentId, "conn-doctor-2", "conn-patient");
        Assert.True(admitted.Success);
        Assert.Contains(admitted.Peers, p => p.ConnectionId == "conn-doctor-2");
    }

    [Fact]
    public void Admitted_patient_leaving_reports_the_doctor_as_the_remaining_admitted_peer()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        rooms.Admit(AppointmentId, "conn-doctor", "conn-patient");

        var left = rooms.Leave("conn-patient");
        Assert.True(left.Removed);
        Assert.True(left.WasAdmitted);
        Assert.Single(left.RemainingAdmitted);
        Assert.Equal("conn-doctor", left.RemainingAdmitted[0].ConnectionId);
        Assert.Single(left.RemainingDoctors);
        Assert.False(rooms.CanSignal("conn-patient", "conn-doctor", AppointmentId));
    }

    [Fact]
    public void Rejoining_same_room_on_the_same_connection_keeps_waiting_or_admitted_state()
    {
        var rooms = new VideoRoomRegistry();
        rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        var waitingAgain = rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        Assert.False(waitingAgain.Joined);
        Assert.False(waitingAgain.Admitted);

        rooms.Join(AppointmentId, "conn-doctor", Roles.Doctor, "Dr. Salma Hassan");
        rooms.Admit(AppointmentId, "conn-doctor", "conn-patient");
        var admittedAgain = rooms.Join(AppointmentId, "conn-patient", Roles.Patient, "Lisa Holloway");
        Assert.False(admittedAgain.Joined);
        Assert.True(admittedAgain.Admitted);
        Assert.Contains(admittedAgain.Peers, p => p.ConnectionId == "conn-doctor");
    }
}
