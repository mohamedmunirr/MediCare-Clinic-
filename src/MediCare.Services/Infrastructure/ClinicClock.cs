using MediCare.Services.Contracts.Common;
using Microsoft.Extensions.Configuration;

namespace MediCare.Services.Infrastructure;

public sealed class ClinicClock : IClinicClock
{
    private readonly TimeProvider _time;

    public ClinicClock() : this(TimeProvider.System, FindClinicZone()) { }

    public ClinicClock(IConfiguration config)
        : this(TimeProvider.System, Find(config["Clinic:TimeZone"] ?? "Africa/Cairo")) { }

    public ClinicClock(TimeProvider time, TimeZoneInfo zone)
    {
        _time = time;
        TimeZone = zone;
    }

    public TimeZoneInfo TimeZone { get; }
    public TimeZoneInfo Zone => TimeZone;
    public DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    public static TimeZoneInfo FindClinicZone() => Find("Africa/Cairo");

    // IANA id on Linux/Azure Linux, Windows id as fallback, UTC as the last resort.
    private static TimeZoneInfo Find(string id)
    {
        foreach (var candidate in new[] { id, "Africa/Cairo", "Egypt Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(candidate); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Utc;
    }

    public DateTime ToUtc(DateOnly clinicDate, TimeSpan clinicTime)
    {
        var local = clinicDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified) + clinicTime;
        if (TimeZone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZone);
    }

    public DateTime ToUtc(DateTime clinicLocal)
    {
        var local = DateTime.SpecifyKind(clinicLocal, DateTimeKind.Unspecified);
        if (TimeZone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZone);
    }

    public DateTime ToClinicTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone);

    public DateOnly ClinicDate(DateTime utc) => DateOnly.FromDateTime(ToClinicTime(utc));
}
