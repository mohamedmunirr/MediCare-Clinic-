using MediCare.Services.Contracts.Common;
using MediCare.Services.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Services.Registration;

public static class ClinicClockRegistration
{
    public static IServiceCollection AddClinicClock(this IServiceCollection s) =>
        s.AddSingleton<IClinicClock, ClinicClock>();
}
