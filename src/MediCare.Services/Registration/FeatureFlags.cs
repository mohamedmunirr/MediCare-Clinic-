using Microsoft.Extensions.Configuration;

namespace MediCare.Services.Registration;

public static class FeatureFlags
{
    // appsettings: "Features": { "UseFakeAppointment": true }. Default is Fake until the real service is merged.
    public static bool UseFake(IConfiguration config, string name) => config.GetValue<bool?>($"Features:UseFake{name}") ?? true;

    public static InvalidOperationException NotReady(string name) =>
        new($"The real {name} service is not implemented yet. Set Features:UseFake{name} to true.");
}
