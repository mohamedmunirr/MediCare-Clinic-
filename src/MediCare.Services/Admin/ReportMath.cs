using MediCare.Data.Enums;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Admin;

// Owner: Ashraf. The report arithmetic, shared by FakeReportService and ReportService so both give the same numbers
// for the same data. Callers pass plain rows; nothing here touches the database.
public static class ReportMath
{
    public static readonly string[] AgeBands = { "Under 18", "18-29", "30-44", "45-59", "60+" };
    public const string Unknown = "Not set";

    public record VisitRow(DateTime StartUtc);
    public record PaymentRow(DateTime AppointmentStartUtc, PaymentStatus Status, decimal Amount, string Specialty);
    public record PersonRow(string? Gender, DateOnly? DateOfBirth);

    // Count = appointments that start in the month (every status). Revenue = Paid payments for those appointments.
    public static IReadOnlyList<MonthlyPoint> Monthly(int year, IEnumerable<VisitRow> visits, IEnumerable<PaymentRow> payments)
    {
        var counts = new int[13];
        var revenue = new decimal[13];
        foreach (var v in visits) if (v.StartUtc.Year == year) counts[v.StartUtc.Month]++;
        foreach (var p in payments)
            if (p.Status == PaymentStatus.Paid && p.AppointmentStartUtc.Year == year) revenue[p.AppointmentStartUtc.Month] += p.Amount;
        return Enumerable.Range(1, 12).Select(m => new MonthlyPoint(m, counts[m], revenue[m])).ToList();
    }

    public static RevenueReportDto Revenue(int year, IEnumerable<PaymentRow> payments)
    {
        var inYear = payments.Where(p => p.AppointmentStartUtc.Year == year).ToList();
        var paid = inYear.Where(p => p.Status == PaymentStatus.Paid).ToList();
        return new RevenueReportDto(year,
            paid.Sum(p => p.Amount),
            inYear.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.Amount),
            paid.GroupBy(p => p.Specialty).Select(g => new NamedAmount(g.Key, g.Sum(p => p.Amount)))
                .OrderByDescending(x => x.Amount).ThenBy(x => x.Name).ToList());
    }

    public static DemographicsDto Demographics(IEnumerable<PersonRow> people, DateOnly today)
    {
        var list = people.ToList();
        var gender = list.GroupBy(p => string.IsNullOrWhiteSpace(p.Gender) ? Unknown : p.Gender!.Trim())
            .Select(g => new NamedCount(g.Key, g.Count()))
            .OrderBy(x => x.Name == Unknown).ThenByDescending(x => x.Count).ThenBy(x => x.Name).ToList();

        var bands = AgeBands.ToDictionary(b => b, _ => 0);
        var unknownAge = 0;
        foreach (var p in list)
        {
            if (p.DateOfBirth is not DateOnly dob) { unknownAge++; continue; }
            bands[Band(Age(dob, today))]++;
        }
        var ages = AgeBands.Select(b => new NamedCount(b, bands[b])).ToList();
        if (unknownAge > 0) ages.Add(new NamedCount(Unknown, unknownAge));
        return new DemographicsDto(list.Count, gender, ages);
    }

    public static IReadOnlyList<NamedCount> Top(IEnumerable<string> names, int take) =>
        names.GroupBy(n => n).Select(g => new NamedCount(g.Key, g.Count()))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(Math.Max(0, take)).ToList();

    public static int Age(DateOnly dob, DateOnly today)
    {
        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age)) age--;
        return age;
    }

    public static string Band(int age) => age switch
    {
        < 18 => AgeBands[0],
        < 30 => AgeBands[1],
        < 45 => AgeBands[2],
        < 60 => AgeBands[3],
        _ => AgeBands[4]
    };
}
