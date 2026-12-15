using MediCare.Services.Infrastructure;
using MediCare.Tests.Helpers;

namespace MediCare.Tests.Time;

public class ClinicClockTests
{
    private static ClinicClock At(DateTime utcNow) => new(new FixedTimeProvider(utcNow), ClinicClock.FindClinicZone());

    [Fact]
    public void Cairo_is_two_hours_ahead_of_UTC_in_winter()
    {
        var clock = At(new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc));

        Assert.Equal(new DateTime(2026, 12, 1, 22, 0, 0), clock.ToClinicTime(clock.UtcNow));
    }

    [Fact]
    public void Summer_offset_is_never_smaller_than_the_winter_offset()
    {
        var clock = At(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var winter = clock.Zone.GetUtcOffset(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));
        var summer = clock.Zone.GetUtcOffset(new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc));

        Assert.True(summer >= winter);
    }

    [Fact]
    public void Converting_to_clinic_time_and_back_returns_the_same_UTC_time()
    {
        var clock = At(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        foreach (var utc in new[]
                 {
                     new DateTime(2026, 12, 1, 7, 30, 0, DateTimeKind.Utc),
                     new DateTime(2026, 7, 15, 18, 0, 0, DateTimeKind.Utc),
                     new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                 })
        {
            Assert.Equal(utc, clock.ToUtc(clock.ToClinicTime(utc)));
        }
    }

    [Fact]
    public void A_time_read_from_the_database_without_a_kind_is_treated_as_UTC()
    {
        var clock = At(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var fromDb = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Unspecified);

        Assert.Equal(new DateTime(2026, 12, 1, 11, 0, 0), clock.ToClinicTime(fromDb));
    }

    [Fact]
    public void UtcNow_follows_the_time_provider()
    {
        var time = new FixedTimeProvider(new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc));
        var clock = new ClinicClock(time, ClinicClock.FindClinicZone());
        time.Advance(TimeSpan.FromHours(2));

        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), clock.UtcNow);
    }
}
