using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediCare.Tests.Helpers;

public class TestAuthHandlerTests
{
    private static async Task<AuthenticateResult> AuthenticateAsync(Action<IHeaderDictionary> headers)
    {
        var handler = new TestAuthHandler(new StaticOptionsMonitor<AuthenticationSchemeOptions>(new AuthenticationSchemeOptions()),
            NullLoggerFactory.Instance, UrlEncoder.Default);
        var context = new DefaultHttpContext();
        headers(context.Request.Headers);
        await handler.InitializeAsync(new AuthenticationScheme(TestAuthHandler.SchemeName, null, typeof(TestAuthHandler)), context);
        return await handler.AuthenticateAsync();
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Doctor")]
    [InlineData("Admin")]
    public async Task Role_header_signs_the_request_in_with_that_role(string role)
    {
        var result = await AuthenticateAsync(h => h[TestAuthHandler.RoleHeader] = role);

        Assert.True(result.Succeeded);
        Assert.True(result.Principal!.IsInRole(role));
        Assert.Equal(TestAuthHandler.DefaultUserId, result.Principal.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    [Fact]
    public async Task User_header_becomes_the_user_id()
    {
        var result = await AuthenticateAsync(h =>
        {
            h[TestAuthHandler.RoleHeader] = "Doctor";
            h[TestAuthHandler.UserHeader] = "doctor-42";
        });

        Assert.Equal("doctor-42", result.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("doctor-42", result.Principal!.Identity!.Name);
    }

    [Fact]
    public async Task Request_without_a_role_header_stays_anonymous()
    {
        var result = await AuthenticateAsync(_ => { });

        Assert.False(result.Succeeded);
        Assert.True(result.None);
    }

    [Fact]
    public async Task Blank_role_header_stays_anonymous()
    {
        var result = await AuthenticateAsync(h => h[TestAuthHandler.RoleHeader] = "  ");

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Signed_in_user_is_not_in_other_roles()
    {
        var result = await AuthenticateAsync(h => h[TestAuthHandler.RoleHeader] = "Patient");

        Assert.False(result.Principal!.IsInRole("Admin"));
    }
}
