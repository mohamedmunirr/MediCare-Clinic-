using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Helpers;

// Owner: Natalie. Small helpers around TestAuthHandler so a test reads as one line.
public static class TestAuth
{
    // services.AddTestAuth();   (use inside WebApplicationFactory.ConfigureTestServices)
    public static AuthenticationBuilder AddTestAuth(this IServiceCollection services) =>
        services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

    // client.As("Doctor", "doctor-user-id").GetAsync("/Dashboard/Doctor");
    public static HttpClient As(this HttpClient client, string role, string? userId = null)
    {
        client.DefaultRequestHeaders.Remove(TestAuthHandler.RoleHeader);
        client.DefaultRequestHeaders.Remove(TestAuthHandler.UserHeader);
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, role);
        if (!string.IsNullOrWhiteSpace(userId)) client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId);
        return client;
    }

    public static HttpClient AsAnonymous(this HttpClient client)
    {
        client.DefaultRequestHeaders.Remove(TestAuthHandler.RoleHeader);
        client.DefaultRequestHeaders.Remove(TestAuthHandler.UserHeader);
        return client;
    }
}
