using MediCare.Services.Contracts.Common;

namespace MediCare.Web.Hubs;

// In-memory waiting-room state for the online video consultation (single-server demo, like the SignalR backplane).
// The appointment's doctor is the host and is admitted on join; a patient enters the waiting room first and may
// exchange WebRTC signaling only after that appointment's doctor admits them. Membership is connection based
// because the hub relays signals between SignalR connection ids.
public sealed class VideoRoomRegistry
{
    public sealed record Member(string ConnectionId, int AppointmentId, string Role, string DisplayName, bool Admitted);

    public sealed record JoinSnapshot(
        bool Joined,
        bool Admitted,
        bool DoctorInRoom,
        IReadOnlyList<Member> Peers,
        IReadOnlyList<Member> Waiting);

    public sealed record AdmitOutcome(
        bool Success,
        string? Error,
        Member? AdmittedPatient,
        IReadOnlyList<Member> Peers,
        IReadOnlyList<Member> Doctors,
        IReadOnlyList<Member> Waiting);

    public sealed record LeaveOutcome(
        bool Removed,
        int AppointmentId,
        string Role,
        bool WasAdmitted,
        IReadOnlyList<Member> RemainingAdmitted,
        IReadOnlyList<Member> RemainingDoctors,
        IReadOnlyList<Member> WaitingPatients,
        bool DoctorStillInRoom);

    private readonly object _sync = new();
    private readonly Dictionary<string, Member> _members = new(StringComparer.Ordinal);

    public JoinSnapshot Join(int appointmentId, string connectionId, string role, string displayName)
    {
        lock (_sync)
        {
            var joined = false;
            if (!_members.TryGetValue(connectionId, out var existing) || existing.AppointmentId != appointmentId)
            {
                joined = true;
                var admitted = role == Roles.Doctor; // the doctor hosts the consultation; patients wait for admission
                _members[connectionId] = new Member(connectionId, appointmentId, role, displayName, admitted);
            }

            var me = _members[connectionId];
            var members = _members.Values.Where(m => m.AppointmentId == appointmentId).ToList();
            var peers = me.Admitted
                ? members.Where(m => m.Admitted && m.ConnectionId != connectionId).ToList()
                : new List<Member>();
            var waiting = me.Role == Roles.Doctor
                ? members.Where(m => !m.Admitted).ToList()
                : new List<Member>();
            var doctorInRoom = members.Any(m => m.Admitted && m.Role == Roles.Doctor);
            return new JoinSnapshot(joined, me.Admitted, doctorInRoom, peers, waiting);
        }
    }

    public AdmitOutcome Admit(int appointmentId, string doctorConnectionId, string targetConnectionId)
    {
        lock (_sync)
        {
            if (!_members.TryGetValue(doctorConnectionId, out var caller) || caller.AppointmentId != appointmentId)
                return FailedAdmit("You are not in this consultation room.");
            if (caller.Role != Roles.Doctor)
                return FailedAdmit("Only the doctor can admit a patient from the waiting room.");
            if (!caller.Admitted)
                return FailedAdmit("You are not in this consultation room.");
            if (string.IsNullOrWhiteSpace(targetConnectionId) || !_members.TryGetValue(targetConnectionId, out var target) ||
                target.AppointmentId != appointmentId)
                return FailedAdmit("The patient is no longer in the waiting room.");
            if (target.Role != Roles.Patient)
                return FailedAdmit("Only a waiting patient can be admitted to the consultation.");
            if (target.Admitted)
                return FailedAdmit("The patient is already in the consultation.");

            var admitted = target with { Admitted = true };
            _members[targetConnectionId] = admitted;
            var members = _members.Values.Where(m => m.AppointmentId == appointmentId).ToList();
            var peers = members.Where(m => m.Admitted && m.ConnectionId != targetConnectionId).ToList();
            var doctors = members.Where(m => m.Admitted && m.Role == Roles.Doctor).ToList();
            var waiting = members.Where(m => !m.Admitted).ToList();
            return new AdmitOutcome(true, null, admitted, peers, doctors, waiting);
        }
    }

    public LeaveOutcome Leave(string connectionId)
    {
        lock (_sync)
        {
            if (!_members.Remove(connectionId, out var member))
                return new LeaveOutcome(false, 0, string.Empty, false, Array.Empty<Member>(), Array.Empty<Member>(),
                    Array.Empty<Member>(), false);

            var members = _members.Values.Where(m => m.AppointmentId == member.AppointmentId).ToList();
            var remainingAdmitted = members.Where(m => m.Admitted).ToList();
            var remainingDoctors = remainingAdmitted.Where(m => m.Role == Roles.Doctor).ToList();
            var waitingPatients = members.Where(m => !m.Admitted).ToList();
            return new LeaveOutcome(true, member.AppointmentId, member.Role, member.Admitted,
                remainingAdmitted, remainingDoctors, waitingPatients, remainingDoctors.Count > 0);
        }
    }

    public Member? GetMember(string connectionId)
    {
        lock (_sync)
        {
            return _members.TryGetValue(connectionId, out var member) ? member : null;
        }
    }

    public IReadOnlyList<Member> GetAdmittedDoctors(int appointmentId)
    {
        lock (_sync)
        {
            return _members.Values
                .Where(m => m.AppointmentId == appointmentId && m.Admitted && m.Role == Roles.Doctor)
                .ToList();
        }
    }

    public IReadOnlyList<Member> GetWaitingPatients(int appointmentId)
    {
        lock (_sync)
        {
            return _members.Values
                .Where(m => m.AppointmentId == appointmentId && !m.Admitted)
                .ToList();
        }
    }

    public bool CanSignal(string senderConnectionId, string targetConnectionId, int appointmentId)
    {
        lock (_sync)
        {
            return _members.TryGetValue(senderConnectionId, out var sender)
                && _members.TryGetValue(targetConnectionId, out var target)
                && sender.ConnectionId != target.ConnectionId
                && sender.AppointmentId == appointmentId
                && target.AppointmentId == appointmentId
                && sender.Admitted
                && target.Admitted;
        }
    }

    private static AdmitOutcome FailedAdmit(string error) =>
        new(false, error, null, Array.Empty<Member>(), Array.Empty<Member>(), Array.Empty<Member>());
}
