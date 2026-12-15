using System.Security.Claims;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Fakes;

namespace MediCare.Web.Infrastructure;

// Development-only identities. This is deliberately separate from production Identity.
public static class DevRole
{
    public const string CookieName = "dev_role";
    public const string UserCookieName = "dev_user";

    // Same user ids as DemoData, so the seeded database has these users (Notification FK). Admin is seeded as dev-admin.
    public static readonly Dictionary<string, (string UserId, string Name, int? PatientId, int? DoctorId)> Users = new()
    {
        [Roles.Patient] = ("pat-user-1", "Ahmed Mansour", 1, null),
        [Roles.Doctor] = ("doc-user-1", "Dr. Salma Hassan", null, 1),
        [Roles.Admin] = ("dev-admin", "MediCare Admin", null, null)
    };
}

public class DevRoleMiddleware
{
    private readonly RequestDelegate _next;
    private readonly FakeStore _store;

    public DevRoleMiddleware(RequestDelegate next, FakeStore store)
    {
        _next = next;
        _store = store;
    }

    public Task InvokeAsync(HttpContext ctx)
    {
        // A real Identity session always wins over stale development role-switcher cookies.
        if (ctx.User.Identity?.IsAuthenticated == true) return _next(ctx);

        if (ctx.Request.Cookies.TryGetValue(DevRole.UserCookieName, out var userId) && !string.IsNullOrWhiteSpace(userId))
        {
            var account = _store.Accounts.FirstOrDefault(a => a.UserId == userId);
            if (account is not null)
            {
                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, account.UserId),
                    new(ClaimTypes.Name, account.FullName),
                    new(ClaimTypes.Email, account.Email),
                    new(ClaimTypes.Role, account.Role)
                };
                if (account.PatientId is int patientId) claims.Add(new Claim("patient_id", patientId.ToString()));
                if (account.DoctorId is int doctorId) claims.Add(new Claim("doctor_id", doctorId.ToString()));
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "DevFakeAccount"));
            }
        }
        else if (ctx.Request.Cookies.TryGetValue(DevRole.CookieName, out var role) && role is not null && DevRole.Users.TryGetValue(role, out var u))
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, u.UserId),
                new(ClaimTypes.Name, u.Name),
                new(ClaimTypes.Role, role)
            };
            if (u.PatientId is int pid) claims.Add(new Claim("patient_id", pid.ToString()));
            if (u.DoctorId is int did) claims.Add(new Claim("doctor_id", did.ToString()));
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "DevRole"));
        }

        return _next(ctx);
    }
}
