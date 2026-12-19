using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Booking;
using MediCare.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MediCare.Web.Hubs;

// Owner: online video consultation. SignalR signaling hub for the browser-to-browser WebRTC call. The server only
// relays session descriptions and ICE candidates inside one appointment room; audio and video flow peer to peer.
// Joining is authorized with the same rule as the room page (owner + online + confirmed for doctors). The doctor
// hosts the room and is admitted immediately; a patient enters the waiting room until the doctor admits them.
[Authorize]
public class VideoHub : Hub
{
    public record Participant(string ConnectionId, string Role, string DisplayName);

    public record RoomSnapshot(
        bool Admitted,
        bool DoctorInRoom,
        IReadOnlyList<Participant> Peers,
        IReadOnlyList<Participant> Waiting);

    private const int MaxSignalLength = 200_000;

    private readonly IAppointmentService _appointments;
    private readonly IConsultationJoinNotifier _joinNotifier;
    private readonly VideoRoomRegistry _rooms;

    public VideoHub(IAppointmentService appointments, IConsultationJoinNotifier joinNotifier, VideoRoomRegistry rooms)
    {
        _appointments = appointments;
        _joinNotifier = joinNotifier;
        _rooms = rooms;
    }

    public static string RoomName(int appointmentId) => $"video-{appointmentId}";

    public async Task<RoomSnapshot> JoinRoom(int appointmentId)
    {
        var result = await _appointments.GetByIdAsync(appointmentId);
        if (!result.Success || result.Data is null) throw new HubException("Appointment not found.");

        var decision = VideoRoomPolicy.Authorize(result.Data, Context.User!);
        if (!decision.CanJoin) throw new HubException(decision.DenialReason ?? "You cannot join this consultation.");

        // A connection belongs to one room at a time. Re-invoking JoinRoom on the same room keeps its state.
        var current = _rooms.GetMember(Context.ConnectionId);
        if (current is not null && current.AppointmentId != appointmentId)
        {
            var previous = _rooms.Leave(Context.ConnectionId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, RoomName(previous.AppointmentId));
            await NotifyDepartureAsync(previous);
        }

        var snapshot = _rooms.Join(appointmentId, Context.ConnectionId, decision.Role, decision.SelfName);
        var room = RoomName(appointmentId);
        if (snapshot.Joined)
            await Groups.AddToGroupAsync(Context.ConnectionId, room);

        if (snapshot.Joined)
        {
            var self = new Participant(Context.ConnectionId, decision.Role, decision.SelfName);
            if (snapshot.Admitted)
            {
                // The doctor hosts the consultation. Existing admitted participants and waiting patients are
                // notified directly; only the doctor receives the waiting-room list.
                foreach (var peer in snapshot.Peers)
                    await Clients.Client(peer.ConnectionId).SendAsync("PeerJoined", self);
                foreach (var waitingPatient in snapshot.Waiting)
                    await Clients.Client(waitingPatient.ConnectionId).SendAsync("DoctorJoined", self);

                var otherPresent = snapshot.Peers.Count > 0 || _rooms.GetWaitingPatients(appointmentId).Count > 0;
                if (!otherPresent)
                    await _joinNotifier.NotifyPeerAsync(result.Data, decision.Role);
            }
            else
            {
                // A patient enters the waiting room; the doctor sees them on the room's waiting list and admits them.
                var waiting = _rooms.GetWaitingPatients(appointmentId).Select(ToParticipant).ToList();
                var doctors = _rooms.GetAdmittedDoctors(appointmentId);
                foreach (var doctor in doctors)
                    await Clients.Client(doctor.ConnectionId).SendAsync("WaitingUpdated", waiting);

                if (doctors.Count == 0)
                    await _joinNotifier.NotifyPeerAsync(result.Data, decision.Role);
            }
        }

        return ToSnapshot(snapshot);
    }

    public async Task AdmitParticipant(int appointmentId, string connectionId)
    {
        var outcome = _rooms.Admit(appointmentId, Context.ConnectionId, connectionId);
        if (!outcome.Success || outcome.AdmittedPatient is null)
            throw new HubException(outcome.Error ?? "Could not admit the patient to the consultation.");

        var admitted = ToParticipant(outcome.AdmittedPatient);
        var peers = outcome.Peers.Select(ToParticipant).ToList();

        // Tell the patient they are admitted (and who is already in the call), then update the doctor(s) and the
        // existing admitted participants so WebRTC negotiation starts exactly once.
        await Clients.Client(connectionId).SendAsync("Admitted", peers);
        foreach (var peer in outcome.Peers)
            await Clients.Client(peer.ConnectionId).SendAsync("PeerJoined", admitted);

        var waiting = outcome.Waiting.Select(ToParticipant).ToList();
        foreach (var doctor in outcome.Doctors)
            await Clients.Client(doctor.ConnectionId).SendAsync("WaitingUpdated", waiting);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var outcome = _rooms.Leave(Context.ConnectionId);
        await NotifyDepartureAsync(outcome);
        await base.OnDisconnectedAsync(exception);
    }

    public Task SendOffer(int appointmentId, string targetConnectionId, string sdp) =>
        Relay(appointmentId, targetConnectionId, "Offer", sdp);

    public Task SendAnswer(int appointmentId, string targetConnectionId, string sdp) =>
        Relay(appointmentId, targetConnectionId, "Answer", sdp);

    public Task SendIceCandidate(int appointmentId, string targetConnectionId, string candidateJson) =>
        Relay(appointmentId, targetConnectionId, "IceCandidate", candidateJson);

    private async Task NotifyDepartureAsync(VideoRoomRegistry.LeaveOutcome outcome)
    {
        if (!outcome.Removed) return;

        if (outcome.WasAdmitted)
        {
            foreach (var peer in outcome.RemainingAdmitted)
                await Clients.Client(peer.ConnectionId).SendAsync("PeerLeft", Context.ConnectionId);
        }

        if (outcome.RemainingDoctors.Count > 0)
        {
            var waiting = outcome.WaitingPatients.Select(ToParticipant).ToList();
            foreach (var doctor in outcome.RemainingDoctors)
                await Clients.Client(doctor.ConnectionId).SendAsync("WaitingUpdated", waiting);
        }

        // Waiting patients stay in the waiting room if the doctor drops and can be admitted after the doctor rejoins.
        if (!outcome.DoctorStillInRoom)
        {
            foreach (var patient in outcome.WaitingPatients)
                await Clients.Client(patient.ConnectionId).SendAsync("DoctorLeft");
        }
    }

    private Task Relay(int appointmentId, string targetConnectionId, string method, string payload)
    {
        var me = _rooms.GetMember(Context.ConnectionId);
        if (me is null || me.AppointmentId != appointmentId)
            throw new HubException("You are not in this consultation room.");
        if (!me.Admitted)
            throw new HubException("You are still in the waiting room. The doctor must admit you before the call starts.");
        if (string.IsNullOrWhiteSpace(targetConnectionId) || targetConnectionId == Context.ConnectionId)
            throw new HubException("Invalid participant.");
        if (!_rooms.CanSignal(Context.ConnectionId, targetConnectionId, appointmentId))
            throw new HubException("The other participant is no longer in this consultation.");
        if (string.IsNullOrEmpty(payload) || payload.Length > MaxSignalLength)
            throw new HubException("Invalid call signal.");

        return Clients.Client(targetConnectionId).SendAsync(method, Context.ConnectionId, payload);
    }

    private static RoomSnapshot ToSnapshot(VideoRoomRegistry.JoinSnapshot snapshot) =>
        new(snapshot.Admitted, snapshot.DoctorInRoom,
            snapshot.Peers.Select(ToParticipant).ToList(),
            snapshot.Waiting.Select(ToParticipant).ToList());

    private static Participant ToParticipant(VideoRoomRegistry.Member member) =>
        new(member.ConnectionId, member.Role, member.DisplayName);
}
