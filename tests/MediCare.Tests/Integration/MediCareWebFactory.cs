using System.Security.Claims;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// Owner: Natalie. In-memory WebApplicationFactory for Smoke and Authorization tests using Fakes and TestAuthHandler.
public sealed class MediCareWebFactory : WebApplicationFactory<Program>
{
    private readonly string _environment;

    public MediCareWebFactory() : this("Development") { }

    private MediCareWebFactory(string environment)
    {
        _environment = environment;
    }

    public static MediCareWebFactory ForEnvironment(string environment) => new(environment);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("Database:MigrateOnStart", "false");
        builder.UseSetting("Database:SeedDemoData", "false");
        foreach (var f in new[] { "DoctorDiscovery", "Availability", "Appointment", "Payment", "DoctorProfile", "WorkingHours", "MedicalRecord", "Prescription", "Account", "Patient", "Notification", "Specialization", "ClinicSettings", "Admin", "Report" })
            builder.UseSetting($"Features:UseFake{f}", "true");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:MigrateOnStart"] = "false",
                ["Database:SeedDemoData"] = "false",
                ["Features:UseFakeDoctorDiscovery"] = "true",
                ["Features:UseFakeAvailability"] = "true",
                ["Features:UseFakeAppointment"] = "true",
                ["Features:UseFakePayment"] = "true",
                ["Features:UseFakeDoctorProfile"] = "true",
                ["Features:UseFakeWorkingHours"] = "true",
                ["Features:UseFakeMedicalRecord"] = "true",
                ["Features:UseFakePrescription"] = "true",
                ["Features:UseFakeAccount"] = "true",
                ["Features:UseFakePatient"] = "true",
                ["Features:UseFakeNotification"] = "true",
                ["Features:UseFakeSpecialization"] = "true",
                ["Features:UseFakeClinicSettings"] = "true",
                ["Features:UseFakeAdmin"] = "true",
                ["Features:UseFakeReport"] = "true"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.AddTestAuth();
            services.AddTransient<IClaimsTransformation, TestDomainClaimsTransformation>();
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultScheme = TestAuthHandler.SchemeName;
            });
        });
    }

    public HttpClient CreateHttpsClient(bool allowAutoRedirect = false) =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = allowAutoRedirect
        });

    private sealed class TestDomainClaimsTransformation : IClaimsTransformation
    {
        private readonly FakeStore _store;

        public TestDomainClaimsTransformation(FakeStore store) => _store = store;

        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            if (principal.Identity is not ClaimsIdentity identity || !identity.IsAuthenticated)
                return Task.FromResult(principal);

            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Task.FromResult(principal);

            if (!identity.HasClaim(c => c.Type == "patient_id"))
            {
                var patient = _store.Patients.FirstOrDefault(p => p.UserId == userId);
                if (patient is not null)
                    identity.AddClaim(new Claim("patient_id", patient.Id.ToString()));
            }

            if (!identity.HasClaim(c => c.Type == "doctor_id"))
            {
                var doctor = _store.Doctors.FirstOrDefault(d => d.UserId == userId);
                if (doctor is not null)
                    identity.AddClaim(new Claim("doctor_id", doctor.Id.ToString()));
            }

            return Task.FromResult(principal);
        }
    }
}
