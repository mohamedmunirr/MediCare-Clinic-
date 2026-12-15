using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;

namespace MediCare.Services.AdminManagement;

// Allowed admin moves, matching the prototype:
// Pending -> Approve | Reject, Approved -> Suspend, Suspended -> Reinstate, Rejected -> Approve.
public static class DoctorStatusTransitions
{
    private static readonly Dictionary<DoctorStatus, (DoctorAdminAction Action, DoctorStatus Target)[]> Map = new()
    {
        [DoctorStatus.Pending] = new[] { (DoctorAdminAction.Approve, DoctorStatus.Approved), (DoctorAdminAction.Reject, DoctorStatus.Rejected) },
        [DoctorStatus.Approved] = new[] { (DoctorAdminAction.Suspend, DoctorStatus.Suspended) },
        [DoctorStatus.Suspended] = new[] { (DoctorAdminAction.Reinstate, DoctorStatus.Approved) },
        [DoctorStatus.Rejected] = new[] { (DoctorAdminAction.Approve, DoctorStatus.Approved) },
    };

    public static IReadOnlyList<DoctorAdminAction> AllowedFrom(DoctorStatus current) =>
        Map.TryGetValue(current, out var moves) ? moves.Select(m => m.Action).ToList() : Array.Empty<DoctorAdminAction>();

    public static bool TryGetTarget(DoctorStatus current, DoctorAdminAction action, out DoctorStatus target)
    {
        target = current;
        if (!Map.TryGetValue(current, out var moves)) return false;
        foreach (var m in moves)
            if (m.Action == action) { target = m.Target; return true; }
        return false;
    }
}
