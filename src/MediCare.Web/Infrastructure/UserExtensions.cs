using System.Security.Claims;

namespace MediCare.Web.Infrastructure;

// Use these in controllers instead of parsing claims by hand.
public static class UserExtensions
{
    public static string? GetUserId(this ClaimsPrincipal u) => u.FindFirstValue(ClaimTypes.NameIdentifier);
    public static int? GetPatientId(this ClaimsPrincipal u) => int.TryParse(u.FindFirstValue("patient_id"), out var id) ? id : null;
    public static int? GetDoctorId(this ClaimsPrincipal u) => int.TryParse(u.FindFirstValue("doctor_id"), out var id) ? id : null;
}
