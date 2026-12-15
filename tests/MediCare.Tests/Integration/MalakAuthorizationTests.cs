using System.Net;
using System.Text.Json;
using MediCare.Services.Contracts.Common;
using MediCare.Tests.Helpers;

namespace MediCare.Tests.Integration;

// Owner: Malak (with Natalie's helpers). Authorization cases for the account and notification areas.
// The page-level cases (anonymous redirect, role areas) are in Natalie's AuthorizationTests; these cover what that file does not:
// the unread-count endpoint used by the bell, the SignalR hub, anti-forgery on state-changing actions, and the signed-in redirect.
public class MalakAuthorizationTests : IClassFixture<MediCareWebFactory>
{
    private readonly MediCareWebFactory _factory;

    public MalakAuthorizationTests(MediCareWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Unread_count_redirects_anonymous_users_to_login()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.AsAnonymous().GetAsync("/Notifications/UnreadCount");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Roles.Patient, "pat-user-1")]
    [InlineData(Roles.Doctor, "doc-user-1")]
    [InlineData(Roles.Admin, "dev-admin")]
    public async Task Unread_count_returns_a_json_number_for_every_signed_in_role(string role, string userId)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).GetAsync("/Notifications/UnreadCount");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("json", response.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("count").GetInt32() >= 0);
    }

    [Fact]
    public async Task Notification_hub_refuses_anonymous_connections()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.AsAnonymous().PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", new StringContent(""));

        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Redirect,
            $"Expected 401 or a redirect to login, got {(int)response.StatusCode}");
    }

    [Theory]
    [InlineData(Roles.Patient, "pat-user-1")]
    [InlineData(Roles.Doctor, "doc-user-1")]
    [InlineData(Roles.Admin, "dev-admin")]
    public async Task Notification_hub_accepts_signed_in_users(string role, string userId)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", new StringContent(""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Patient, "pat-user-1", "/Notifications/MarkAllRead")]
    [InlineData(Roles.Patient, "pat-user-1", "/Notifications/MarkRead?id=1")]
    [InlineData(Roles.Patient, "pat-user-1", "/Notifications/Preferences")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Notifications/MarkAllRead")]
    [InlineData(Roles.Admin, "dev-admin", "/Notifications/Preferences")]
    [InlineData(Roles.Patient, "pat-user-1", "/PatientProfile/Update")]
    public async Task Signed_in_post_without_an_anti_forgery_token_is_rejected(string role, string userId, string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).PostAsync(path, new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/SignUp")]
    public async Task Signed_in_users_are_sent_to_their_dashboard_instead_of_the_login_forms(string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location;

        Assert.NotNull(location);

        var redirectUri = location!.IsAbsoluteUri
            ? location
            : new Uri(client.BaseAddress!, location);

        Assert.StartsWith(
            "/Dashboard",
            redirectUri.AbsolutePath,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Signed_in_pages_load_the_live_notification_client_and_anonymous_pages_do_not()
    {
        using var client = _factory.CreateHttpsClient();

        var signedIn = await (await client.As(Roles.Patient, "pat-user-1").GetAsync("/Dashboard/Patient")).Content.ReadAsStringAsync();
        var anonymous = await (await client.AsAnonymous().GetAsync("/Account/Login")).Content.ReadAsStringAsync();

        Assert.Contains("data-bell", signedIn);
        Assert.Contains("data-notification-panel", signedIn);
        Assert.Contains("data-recent-url", signedIn);
        Assert.DoesNotContain("href=\"/Notifications\"", signedIn);
        Assert.Contains("notifications.js", signedIn);
        Assert.DoesNotContain("data-bell", anonymous);
        Assert.DoesNotContain("notifications.js", anonymous);
    }


    [Theory]
    [InlineData(Roles.Patient, "pat-user-1", "/Dashboard/Patient")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Dashboard/Doctor")]
    [InlineData(Roles.Admin, "dev-admin", "/Dashboard/Admin")]
    public async Task Legacy_notifications_url_redirects_to_the_role_dashboard(string role, string userId, string expectedPath)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).GetAsync("/Notifications");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var location = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location
            : new Uri(client.BaseAddress!, response.Headers.Location);
        Assert.True(string.Equals(expectedPath, location.AbsolutePath, StringComparison.OrdinalIgnoreCase),
            $"Expected redirect to {expectedPath}, got {location.AbsolutePath}.");
    }

    [Theory]
    [InlineData(Roles.Patient, "pat-user-1")]
    [InlineData(Roles.Doctor, "doc-user-1")]
    [InlineData(Roles.Admin, "dev-admin")]
    public async Task Recent_notifications_endpoint_returns_the_popover_payload(string role, string userId)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.As(role, userId).GetAsync("/Notifications/Recent");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("json", response.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(body);
        Assert.True(json.RootElement.TryGetProperty("count", out _));
        Assert.True(json.RootElement.TryGetProperty("items", out _));
    }
}
