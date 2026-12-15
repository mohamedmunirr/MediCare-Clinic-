using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Admin;

// Owner: Ashraf. Validation shared by the Fake and real admin services, so both reject the same input.
public static class AdminRules
{
    public const int SpecializationNameMax = 100;   // Specializations.Name nvarchar(100)
    public const int ClinicNameMax = 150;           // ClinicSettings.ClinicName nvarchar(150)

    public static ServiceResult? ValidateSpecializationName(string? name)
    {
        var n = name?.Trim() ?? "";
        if (n.Length == 0) return ServiceResult.Fail(ErrorCodes.Invalid, "Enter a specialization name.");
        if (n.Length > SpecializationNameMax) return ServiceResult.Fail(ErrorCodes.Invalid, $"Keep the name under {SpecializationNameMax} characters.");
        return null;
    }

    public static ServiceResult? ValidateSettings(ClinicSettingsDto s)
    {
        if (string.IsNullOrWhiteSpace(s.ClinicName)) return ServiceResult.Fail(ErrorCodes.Invalid, "Enter the clinic name.");
        if (s.ClinicName.Trim().Length > ClinicNameMax) return ServiceResult.Fail(ErrorCodes.Invalid, $"Keep the clinic name under {ClinicNameMax} characters.");
        if (s.DefaultSlotMinutes is < 5 or > 240) return ServiceResult.Fail(ErrorCodes.Invalid, "The default slot must be between 5 and 240 minutes.");
        if (s.ReminderHours is < 1 or > 168) return ServiceResult.Fail(ErrorCodes.Invalid, "Reminders must be sent between 1 and 168 hours before the visit.");
        return null;
    }
}
