namespace MediCare.Services.Contracts.Common;

// Unified clinic clock contract (Mohamed + Natalie).
// Database values are UTC; doctor working hours are stored in clinic local time (Africa/Cairo).
public interface IClinicClock
{
    DateTime UtcNow { get; }
    TimeZoneInfo TimeZone { get; }
    TimeZoneInfo Zone => TimeZone;

    DateTime ToClinicTime(DateTime utc);
    DateOnly ClinicDate(DateTime utc);
    DateTime ToUtc(DateTime clinicLocal);
    DateTime ToUtc(DateOnly clinicDate, TimeSpan clinicTime);
}
