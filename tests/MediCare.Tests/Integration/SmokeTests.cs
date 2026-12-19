using System.Net;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// Owner: Natalie. End-to-end Smoke Tests across public, Patient, Doctor, and Admin routes (Day 8).
public class SmokeTests : IClassFixture<MediCareWebFactory>
{
    private readonly MediCareWebFactory _factory;

    public SmokeTests(MediCareWebFactory factory) => _factory = factory;

    [Theory]
    [InlineData("/")]
    [InlineData("/?Name=Salma")]
    [InlineData("/DoctorProfiles/Profile/1")]
    [InlineData("/Account/Login")]
    [InlineData("/Account/SignUp")]
    [InlineData("/Home/AccessDenied")]
    [InlineData("/health")]
    [InlineData("/dev/ui-kit")]
    public async Task Public_and_dev_pages_return_200_in_development(string path)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.AsAnonymous().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/Error", HttpStatusCode.InternalServerError, "Something went wrong")]
    [InlineData("/Error/404", HttpStatusCode.NotFound, "Page not found")]
    [InlineData("/Error/403", HttpStatusCode.Forbidden, "Access denied")]
    public async Task Error_pages_return_expected_status_and_message(string path, HttpStatusCode expected, string expectedText)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.AsAnonymous().GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(expected, response.StatusCode);
        Assert.Contains(expectedText, html);
    }

    [Fact]
    public async Task Ui_kit_reference_page_is_blocked_in_production()
    {
        using var prodFactory = MediCareWebFactory.ForEnvironment("Production");
        using var client = prodFactory.CreateHttpsClient();

        var response = await client.AsAnonymous().GetAsync("/dev/ui-kit");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/DoctorProfiles/Profile/999999")]
    [InlineData("/DoctorProfiles/Profile/0")]
    public async Task Missing_doctor_profile_returns_404_friendly_page(string path)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.AsAnonymous().GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Doctor not found", html);
    }

    [Theory]
    [InlineData("/MyCare")]
    [InlineData("/MyCare?scope=upcoming")]
    [InlineData("/MyCare?scope=past&status=Completed")]
    [InlineData("/Prescriptions")]
    [InlineData("/Appointments")]
    [InlineData("/Book/1")]
    [InlineData("/PatientProfile")]
    [InlineData("/api/doctors/1/slots?start=2026-12-07T00:00:00Z&end=2026-12-14T00:00:00Z")]
    public async Task Patient_pages_and_slots_api_return_200(string path)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Removed_patient_dashboard_returns_404_and_dashboard_root_redirects_to_my_care()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        client.As(Roles.Patient, "pat-user-1");

        var removed = await client.GetAsync("/Dashboard/Patient");
        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);

        var root = await client.GetAsync("/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, root.StatusCode);
        var location = root.Headers.Location;
        Assert.NotNull(location);
        var redirectPath = location!.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
        Assert.Equal("/", redirectPath);
    }

    [Fact]
    public async Task Missing_prescription_print_returns_404_with_friendly_state()
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Prescriptions/Print/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Prescription not found", html);
    }

    [Theory]
    [InlineData("/Dashboard/Doctor")]
    public async Task Doctor_pages_return_200(string path)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.As(Roles.Doctor, "doc-user-1").GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/Admin/Overview")]
    [InlineData("/Admin/Doctors")]
    [InlineData("/Admin/Patients")]
    [InlineData("/Admin/Appointments")]
    [InlineData("/Admin/Settings")]
    [InlineData("/api/admin/reports/summary")]
    [InlineData("/api/admin/reports/monthly?year=2026")]
    [InlineData("/api/admin/reports/top-doctors?take=5")]
    [InlineData("/api/admin/reports/top-specializations?take=5")]
    [InlineData("/api/admin/reports/demographics")]
    [InlineData("/api/admin/reports/revenue?year=2026")]
    public async Task Admin_pages_and_report_endpoints_return_200(string path)
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.As(Roles.Admin, "dev-admin").GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task MyCare_renders_medical_records_prescriptions_and_documents_sections()
    {
        using var client = _factory.CreateHttpsClient();

        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync("/MyCare");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Medical records", html);
        Assert.Contains("Prescriptions", html);
        Assert.Contains("Documents", html);
        Assert.Contains("Read-only", html);
    }

    [Fact]
    public async Task Removed_admin_dashboard_returns_404_and_dashboard_root_redirects_to_admin_overview()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        client.As(Roles.Admin, "dev-admin");

        var removed = await client.GetAsync("/Dashboard/Admin");
        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);

        var root = await client.GetAsync("/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, root.StatusCode);
        var location = root.Headers.Location;
        Assert.NotNull(location);
        var redirectPath = location!.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
        Assert.Equal("/Admin/Overview", redirectPath);
    }

    [Fact]
    public async Task MyCare_and_Prescription_print_render_records_documents_and_html_print_without_pdf()
    {
        using var isolatedFactory = new MediCareWebFactory();
        var store = isolatedFactory.Services.GetRequiredService<FakeStore>();
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        lock (store.Lock)
        {
            store.Records.Add(new MedicalRecordDto(
                901, 1, 1, 1, "Mild chest tightness", "Mild hypertension", "Low sodium diet", now,
                new[] { new DocumentDto(902, "blood-panel.pdf", "application/pdf", 18_432) }));
            store.Prescriptions.Add(new PrescriptionDto(
                903, "RX-90001", 901, now, 30, "Recheck blood pressure in 4 weeks.",
                "Dr. Salma Hassan", "Ahmed Mansour", "Mild hypertension",
                new[] { new PrescriptionItemDto("Atorvastatin", "20 mg", "Once daily, evening", 30) }));
        }

        using var client = isolatedFactory.CreateHttpsClient();
        client.As(Roles.Patient, "pat-user-1");

        var myCareResponse = await client.GetAsync("/MyCare");
        var myCareHtml = await myCareResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, myCareResponse.StatusCode);
        Assert.Contains("Mild hypertension", myCareHtml);
        Assert.Contains("RX-90001", myCareHtml);
        Assert.Contains("blood-panel.pdf", myCareHtml);
        Assert.Contains("/Prescriptions/Print/903", myCareHtml);

        var printResponse = await client.GetAsync("/Prescriptions/Print/903");
        var printHtml = await printResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, printResponse.StatusCode);
        Assert.Contains("Rx #RX-90001", printHtml);
        Assert.Contains("Atorvastatin", printHtml);
        Assert.Contains("data-ui-print", printHtml);
        Assert.DoesNotContain("Download PDF", printHtml);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/DoctorProfiles/Profile/1")]
    [InlineData("/MyCare")]
    [InlineData("/Prescriptions")]
    public async Task Pages_include_responsive_viewport_theme_toggle_and_ui_kit_assets(string path)
    {
        using var client = _factory.CreateHttpsClient();
        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("width=device-width, initial-scale=1", html);
        Assert.Contains("data-ui-theme-toggle", html);
        Assert.Contains("ui-kit.css", html);
        Assert.Contains("ui-kit.js", html);
    }
}
