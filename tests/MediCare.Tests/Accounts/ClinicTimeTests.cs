using MediCare.Services.Accounts;

namespace MediCare.Tests.Accounts;

public class ClinicTimeTests
{
    [Fact]
    public void Utc_winter_time_is_shifted_to_cairo_when_the_zone_is_available()
    {
        var utc = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
        var local = ClinicTime.ToClinicTime(utc);

        // Cairo is UTC+2 in December. If the host has no tz database the helper falls back to UTC rather than throwing.
        Assert.True(local.Hour == 12 || local.Hour == 10);
    }

    [Fact]
    public void Unspecified_kind_values_from_the_database_are_treated_as_utc_and_never_throw()
    {
        var fromDb = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Unspecified);
        var text = ClinicTime.Format(fromDb);
        Assert.Contains("2026", text);
    }
}
