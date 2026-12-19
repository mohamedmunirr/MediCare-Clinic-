using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Discovery;
using MediCare.Services.Fakes;
using MediCare.Services.Implementations.Booking;
using MediCare.Services.Implementations.Doctors;
using MediCare.Services.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Services.Registration;

public static class ServiceRegistrations
{
    public static IServiceCollection AddFakeStore(this IServiceCollection s) =>
        s.AddSingleton<FakeStore>()
         .AddSingleton<IAppointmentServiceLookup, StoreAppointmentLookup>();

    // Shared services
    public static IServiceCollection AddSharedServices(this IServiceCollection s) =>
        s.AddSingleton<IClinicClock, ClinicClock>();

    // Owner: Mohamed + Natalie
    public static IServiceCollection AddBookingFeature(this IServiceCollection s, IConfiguration c)
    {
        if (FeatureFlags.UseFake(c, "DoctorDiscovery")) s.AddScoped<IDoctorDiscoveryService, FakeDoctorDiscoveryService>();
        else s.AddScoped<IDoctorDiscoveryService, DoctorDiscoveryService>();

        s.AddSingleton<IAppointmentFactory, AppointmentFactory>();

        if (FeatureFlags.UseFake(c, "Availability")) s.AddScoped<IAvailabilityService, FakeAvailabilityService>();
        else s.AddScoped<IAvailabilityService, AvailabilityService>();

        if (FeatureFlags.UseFake(c, "Appointment")) s.AddScoped<IAppointmentService, FakeAppointmentService>();
        else s.AddScoped<IAppointmentService, AppointmentService>();

        if (FeatureFlags.UseFake(c, "Payment")) s.AddScoped<IPaymentService, FakePaymentService>();
        else s.AddScoped<IPaymentService, MediCare.Services.Implementations.Payments.PaymentService>();

        return s;
    }

    // Doctors Feature
    public static IServiceCollection AddDoctorsFeature(
        this IServiceCollection s,
        IConfiguration c)
    {
        if (FeatureFlags.UseFake(c, "DoctorProfile"))
            s.AddScoped<IDoctorProfileService, FakeDoctorProfileService>();
        else
            s.AddScoped<IDoctorProfileService, DoctorProfileService>();

        if (FeatureFlags.UseFake(c, "WorkingHours"))
            s.AddScoped<IWorkingHoursService, FakeWorkingHoursService>();
        else
            s.AddScoped<IWorkingHoursService, WorkingHoursService>();

        if (FeatureFlags.UseFake(c, "MedicalRecord"))
            s.AddScoped<IMedicalRecordService, FakeMedicalRecordService>();
        else
            s.AddScoped<IMedicalRecordService, MedicalRecordService>();

        if (FeatureFlags.UseFake(c, "Prescription"))
            s.AddScoped<IPrescriptionService, FakePrescriptionService>();
        else
            s.AddScoped<IPrescriptionService, PrescriptionService>();

        var configured = c["Storage:UploadsPath"];

        var root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(AppContext.BaseDirectory, "uploads")
            : configured;

        s.AddSingleton<IFileStorage>(_ => new LocalFileStorage(root));

        return s;
    }

    // Accounts Feature
    public static IServiceCollection AddAccountsFeature(
        this IServiceCollection s,
        IConfiguration c)
    {
        if (FeatureFlags.UseFake(c, "Account")) s.AddScoped<IAccountService, FakeAccountService>();
        else s.AddScoped<IAccountService, IdentityAccountService>();

        if (FeatureFlags.UseFake(c, "Patient")) s.AddScoped<IPatientService, FakePatientService>();
        else s.AddScoped<IPatientService, EfPatientService>();

        if (FeatureFlags.UseFake(c, "Notification")) s.AddScoped<INotificationService, FakeNotificationService>();
        else s.AddScoped<INotificationService, EfNotificationService>();

        s.AddScoped<INotificationFactory, MediCare.Services.Accounts.NotificationFactory>();
        s.AddScoped<IConsultationJoinNotifier, MediCare.Services.Accounts.ConsultationJoinNotifier>();
        s.AddScoped<IRealtimeNotifier, LogRealtimeNotifier>();
        s.AddHostedService<ReminderWorker>();   // 24h appointment reminders (Reminders:Enabled to switch off)

        var twilioReady = !string.IsNullOrWhiteSpace(c["Notifications:Twilio:AccountSid"])
            && !string.IsNullOrWhiteSpace(c["Notifications:Twilio:AuthToken"])
            && !string.IsNullOrWhiteSpace(c["Notifications:Twilio:FromNumber"]);
        if (twilioReady) s.AddHttpClient<ISmsSender, TwilioSmsSender>();
        else s.AddScoped<ISmsSender, LogSmsSender>();

        var sendGridReady = !string.IsNullOrWhiteSpace(c["Notifications:SendGrid:ApiKey"])
            && !string.IsNullOrWhiteSpace(c["Notifications:SendGrid:FromEmail"]);
        if (sendGridReady) s.AddHttpClient<IEmailSender, SendGridEmailSender>();
        else s.AddScoped<IEmailSender, LogEmailSender>();

        return s;
    }

    // Owner: Natalie + Ashraf
    public static IServiceCollection AddAdminFeature(this IServiceCollection s, IConfiguration c)
    {
        if (FeatureFlags.UseFake(c, "Specialization"))
            s.AddScoped<ISpecializationService, FakeSpecializationService>();
        else
            s.AddScoped<ISpecializationService, MediCare.Services.Admin.SpecializationService>();

        if (FeatureFlags.UseFake(c, "ClinicSettings"))
            s.AddScoped<IClinicSettingsService, FakeClinicSettingsService>();
        else
            s.AddScoped<IClinicSettingsService, MediCare.Services.Admin.ClinicSettingsService>();

        if (FeatureFlags.UseFake(c, "Admin"))
            s.AddScoped<IAdminService, FakeAdminService>();
        else
            s.AddScoped<IAdminService, MediCare.Services.Admin.AdminService>();

        if (FeatureFlags.UseFake(c, "Report"))
            s.AddScoped<IReportService, FakeReportService>();
        else
            s.AddScoped<IReportService, MediCare.Services.Admin.ReportService>();

        return s;
    }
}