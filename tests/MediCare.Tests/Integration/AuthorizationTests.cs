using System.Net;
using MediCare.Services.Contracts.Common;
using MediCare.Tests.Helpers;

namespace MediCare.Tests.Integration;

// Owner: Natalie (+ Malak). Authorization tests verifying anonymous redirects and cross-role boundaries (Day 8).
public class AuthorizationTests : IClassFixture<MediCareWebFactory>
{
    private readonly MediCareWebFactory _factory;

    public AuthorizationTests(MediCareWebFactory factory) => _factory = factory;

    [Theory]
    [InlineData("/Dashboard")]
    [InlineData("/Dashboard/Patient")]
    [InlineData("/Dashboard/Doctor")]
    [InlineData("/Dashboard/Admin")]
    [InlineData("/MyCare")]
    [InlineData("/Prescriptions")]
    [InlineData("/Prescriptions/1")]
    [InlineData("/Prescriptions/Print/1")]
    [InlineData("/Appointments")]
    [InlineData("/Book/1")]
    [InlineData("/PatientProfile")]
    [InlineData("/Notifications")]
    [InlineData("/Notifications/Preferences")]
    [InlineData("/Admin/Overview")]
    [InlineData("/Admin/Doctors")]
    [InlineData("/Admin/Patients")]
    [InlineData("/Admin/Appointments")]
    [InlineData("/Admin/Settings")]
    [InlineData("/api/doctors/1/slots")]
    [InlineData("/api/admin/reports/summary")]
    public async Task Anonymous_requests_to_protected_routes_redirect_to_login(string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.AsAnonymous().GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Roles.Doctor, "doc-user-1", "/MyCare")]
    [InlineData(Roles.Admin, "dev-admin", "/MyCare")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Prescriptions")]
    [InlineData(Roles.Admin, "dev-admin", "/Prescriptions")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Prescriptions/1")]
    [InlineData(Roles.Admin, "dev-admin", "/Prescriptions/1")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Prescriptions/Print/1")]
    [InlineData(Roles.Admin, "dev-admin", "/Prescriptions/Print/1")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Book/1")]
    [InlineData(Roles.Admin, "dev-admin", "/Book/1")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Appointments")]
    [InlineData(Roles.Admin, "dev-admin", "/Appointments")]
    [InlineData(Roles.Doctor, "doc-user-1", "/PatientProfile")]
    [InlineData(Roles.Admin, "dev-admin", "/PatientProfile")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Dashboard/Patient")]
    [InlineData(Roles.Admin, "dev-admin", "/Dashboard/Patient")]
    [InlineData(Roles.Doctor, "doc-user-1", "/api/doctors/1/slots")]
    [InlineData(Roles.Admin, "dev-admin", "/api/doctors/1/slots")]
    public async Task Non_patient_roles_are_denied_access_to_patient_routes(string role, string userId, string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("/Home/AccessDenied", response.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Roles.Patient, "pat-user-1", "/Dashboard/Doctor")]
    [InlineData(Roles.Admin, "dev-admin", "/Dashboard/Doctor")]
    public async Task Non_doctor_roles_are_denied_access_to_doctor_dashboard(string role, string userId, string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("/Home/AccessDenied", response.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Roles.Patient, "pat-user-1", "/Dashboard/Admin")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Dashboard/Admin")]
    [InlineData(Roles.Patient, "pat-user-1", "/Admin/Overview")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Admin/Overview")]
    [InlineData(Roles.Patient, "pat-user-1", "/Admin/Doctors")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Admin/Doctors")]
    [InlineData(Roles.Patient, "pat-user-1", "/Admin/Patients")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Admin/Patients")]
    [InlineData(Roles.Patient, "pat-user-1", "/Admin/Appointments")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Admin/Appointments")]
    [InlineData(Roles.Patient, "pat-user-1", "/Admin/Settings")]
    [InlineData(Roles.Doctor, "doc-user-1", "/Admin/Settings")]
    [InlineData(Roles.Patient, "pat-user-1", "/api/admin/reports/summary")]
    [InlineData(Roles.Doctor, "doc-user-1", "/api/admin/reports/summary")]
    public async Task Non_admin_roles_are_denied_access_to_admin_routes(string role, string userId, string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.As(role, userId).GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("/Home/AccessDenied", response.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/Book/Create")]
    [InlineData("/Appointments/Cancel/1")]
    [InlineData("/PatientProfile/Update")]
    [InlineData("/Admin/Doctors/1/Approve")]
    [InlineData("/Notifications/MarkAllRead")]
    public async Task Anonymous_post_to_state_changing_endpoints_is_blocked(string path)
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);

        var response = await client.AsAnonymous().PostAsync(path, new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>()));

        Assert.True(
            response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized,
            $"Expected redirect, 400, or 401 for anonymous POST {path}, got {(int)response.StatusCode}");
    }
}
