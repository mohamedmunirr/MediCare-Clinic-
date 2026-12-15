using MediCare.Services.Accounts;

namespace MediCare.Tests.Accounts;

public class PhoneNumberNormalizerTests
{
    [Theory]
    [InlineData("+201001234567", "+201001234567")]
    [InlineData("+20 (100) 123-4567", "+201001234567")]
    [InlineData("+1 202-555-0100", "+12025550100")]
    public void Accepts_valid_international_numbers(string input, string expected)
    {
        Assert.True(PhoneNumberNormalizer.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("01001234567")]
    [InlineData("+0201001234567")]
    [InlineData("+201001234567 ext 12")]
    [InlineData("+20100+1234567")]
    [InlineData("+123")]
    [InlineData(null)]
    [InlineData("")]
    public void Rejects_invalid_or_non_e164_numbers(string? input)
    {
        Assert.False(PhoneNumberNormalizer.TryNormalize(input, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }
}
