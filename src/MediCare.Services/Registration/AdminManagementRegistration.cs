using MediCare.Services.AdminManagement;
using MediCare.Services.Contracts.Admin;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Services.Registration;

// Owner: Ashraf. Admin screens built on the other features' interfaces, so there is no Fake/real switch here.
public static class AdminManagementRegistration
{
    public static IServiceCollection AddAdminManagement(this IServiceCollection s) =>
        s.AddScoped<IAdminDoctorService, AdminDoctorService>()
         .AddScoped<IAdminPatientService, AdminPatientService>()
         .AddScoped<IAdminAppointmentService, AdminAppointmentService>();
}
