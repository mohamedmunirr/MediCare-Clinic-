using System.Globalization;

namespace MediCare.Web.Infrastructure;

public static class TimeParsing
{
    // Model binding converts "...Z" values to local time, so dates are parsed as text and converted to UTC explicitly.
    public static bool TryUtc(string? text, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto)) return false;
        utc = dto.UtcDateTime;
        return true;
    }
}
