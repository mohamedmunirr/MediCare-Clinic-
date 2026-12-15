using MediCare.Services.Accounts;

namespace MediCare.Tests.Accounts;

public class ProfileValidationTests
{
    [Fact]
    public void Empty_optional_values_are_accepted()
    {
        Assert.Null(ProfileValidation.Validate(null, null, null, null, null));
        Assert.Null(ProfileValidation.Validate(null, "", " ", "", ""));
    }

    [Theory]
    [InlineData("a+", "A+")]
    [InlineData(" AB- ", "AB-")]
    [InlineData("o+", "O+")]
    public void Blood_type_is_matched_case_insensitively_and_canonicalised(string input, string expected) =>
        Assert.Equal(expected, ProfileValidation.CanonicalBloodType(input));

    [Theory]
    [InlineData("female", "Female")]
    [InlineData("MALE", "Male")]
    [InlineData("other", "Other")]
    public void Gender_is_canonicalised(string input, string expected) =>
        Assert.Equal(expected, ProfileValidation.CanonicalGender(input));

    [Theory]
    [InlineData("C+")]
    [InlineData("positive")]
    public void Unknown_blood_type_is_rejected(string bloodType) =>
        Assert.NotNull(ProfileValidation.Validate(null, null, bloodType, null, null));

    [Fact]
    public void Dates_outside_the_realistic_range_are_rejected()
    {
        Assert.NotNull(ProfileValidation.Validate(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)), null, null, null, null));
        Assert.NotNull(ProfileValidation.Validate(new DateOnly(1800, 1, 1), null, null, null, null));
        Assert.Null(ProfileValidation.Validate(new DateOnly(1990, 6, 15), null, null, null, null));
    }

    [Fact]
    public void Overlong_free_text_is_rejected()
    {
        Assert.NotNull(ProfileValidation.Validate(null, null, null, new string('x', ProfileValidation.MaxAllergiesLength + 1), null));
        Assert.NotNull(ProfileValidation.Validate(null, null, null, null, new string('x', ProfileValidation.MaxMedicalHistoryLength + 1)));
    }
}
