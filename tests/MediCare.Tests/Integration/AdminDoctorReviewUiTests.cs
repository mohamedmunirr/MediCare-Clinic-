using System.Net;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// Admin doctor review shows contact and licence details from AdminDoctorDetailDto, not the public profile.
public class AdminDoctorReviewUiTests
{
    [Fact]
    public async Task Seeded_doctor_review_shows_contact_and_license_while_public_profile_does_not()
    {
        using var factory = new MediCareWebFactory();
        using var admin = factory.CreateHttpsClient();
        var response = await admin.As(Roles.Admin, "dev-admin").GetAsync("/Admin/Doctors?selected=6");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Dr. Mariam Fathy", html);
        Assert.Contains("mariam.fathy@medicare.local", html);
        Assert.Contains("+20 111 000 0006", html);
        Assert.Contains("LIC-55006", html);

        using var publicClient = factory.CreateHttpsClient();
        var publicResponse = await publicClient.AsAnonymous().GetAsync("/DoctorProfiles/Profile/6");
        var publicHtml = WebUtility.HtmlDecode(await publicResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
        Assert.Contains("Dr. Mariam Fathy", publicHtml);
        Assert.DoesNotContain("mariam.fathy@medicare.local", publicHtml);
        Assert.DoesNotContain("+20 111 000 0006", publicHtml);
        Assert.DoesNotContain("LIC-55006", publicHtml);
    }

    [Fact]
    public async Task Newly_registered_doctor_review_shows_their_own_contact_and_license()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        string? userId;
        using (var scope = factory.Services.CreateScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
            var registered = await accounts.RegisterDoctorAsync(new RegisterDoctorRequest(
                "Dr New Person", "new.person@example.test", "+201001234567", "StrongPass1!", 1, "Cairo", 450m, "LIC-NEW-1"));
            Assert.True(registered.Success, registered.Message);
            userId = registered.Data;
        }
        int doctorId;
        lock (store.Lock) doctorId = store.Doctors.Single(d => d.UserId == userId).Id;

        using var client = factory.CreateHttpsClient();
        var response = await client.As(Roles.Admin, "dev-admin").GetAsync($"/Admin/Doctors?selected={doctorId}");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Dr New Person", html);
        Assert.Contains("new.person@example.test", html);
        Assert.Contains("+201001234567", html);
        Assert.Contains("LIC-NEW-1", html);
        Assert.Contains("Pending", html);
    }
}
