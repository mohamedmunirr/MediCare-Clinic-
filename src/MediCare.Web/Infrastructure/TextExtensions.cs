namespace MediCare.Web.Infrastructure;

public static class TextExtensions
{
    // "Dr. Salma Hassan" -> "SH". Titles are skipped; one word gives one letter.
    public static string Initials(this string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => !w.Trim('.').Equals("dr", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (words.Length == 0) return "?";
        var letters = words.Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray();
        return new string(letters);
    }
}
