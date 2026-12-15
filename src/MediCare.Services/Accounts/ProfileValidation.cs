namespace MediCare.Services.Accounts;

/// <summary>Server-side validation and canonical values for patient profile fields (shared by sign-up and My Profile).</summary>
public static class ProfileValidation
{
    public static readonly IReadOnlyList<string> BloodTypes = new[] { "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-" };
    public static readonly IReadOnlyList<string> Genders = new[] { "Female", "Male", "Other" };

    public const int MaxAllergiesLength = 500;       // matches the PatientProfile.Allergies column
    public const int MaxMedicalHistoryLength = 4000;

    public static string? Canonical(string? value, IReadOnlyList<string> allowed)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return allowed.FirstOrDefault(x => string.Equals(x, value.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static string? CanonicalGender(string? gender) => Canonical(gender, Genders);
    public static string? CanonicalBloodType(string? bloodType) => Canonical(bloodType, BloodTypes);

    /// <summary>Returns an error message, or null when every supplied value is acceptable. Empty values are allowed.</summary>
    public static string? Validate(DateOnly? dateOfBirth, string? gender, string? bloodType, string? allergies, string? medicalHistory)
    {
        if (dateOfBirth is DateOnly dob)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (dob > today) return "Date of birth cannot be in the future.";
            if (dob < today.AddYears(-120)) return "Enter a valid date of birth.";
        }
        if (!string.IsNullOrWhiteSpace(gender) && CanonicalGender(gender) is null)
            return "Choose a valid gender option (Female, Male or Other).";
        if (!string.IsNullOrWhiteSpace(bloodType) && CanonicalBloodType(bloodType) is null)
            return "Choose a valid blood type (A+, A-, B+, B-, AB+, AB-, O+ or O-).";
        if (allergies is not null && allergies.Trim().Length > MaxAllergiesLength)
            return $"Allergies must be {MaxAllergiesLength} characters or fewer.";
        if (medicalHistory is not null && medicalHistory.Trim().Length > MaxMedicalHistoryLength)
            return $"Medical history must be {MaxMedicalHistoryLength} characters or fewer.";
        return null;
    }
}
