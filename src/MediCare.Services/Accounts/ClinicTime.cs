namespace MediCare.Services.Accounts;

/// <summary>
/// Converts stored UTC timestamps to clinic (Cairo) time for display and notification text.
/// The database always stores UTC. Cairo/Africa is tried first, then the Windows id "Egypt Standard Time".
/// </summary>
public static class ClinicTime
{
    private static readonly Lazy<TimeZoneInfo> Zone = new(Resolve);

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Utc;
    }

    public static DateTime ToClinicTime(DateTime utc)
    {
        var value = utc.Kind switch
        {
            DateTimeKind.Utc => utc,
            DateTimeKind.Local => utc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)   // values read from the DB are UTC with Kind=Unspecified
        };
        return TimeZoneInfo.ConvertTimeFromUtc(value, Zone.Value);
    }

    public static string Format(DateTime utc, string format = "dd MMM yyyy, HH:mm") =>
        ToClinicTime(utc).ToString(format, System.Globalization.CultureInfo.InvariantCulture);
}
