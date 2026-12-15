using System.Security.Cryptography;
using System.Text;

namespace MediCare.Services.Implementations.Booking;

public static class BookingRef
{
    // No 0/O/1/I/L so the reference is easy to read out over the phone.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string New()
    {
        Span<byte> bytes = stackalloc byte[7];
        RandomNumberGenerator.Fill(bytes);
        var sb = new StringBuilder("MC-");
        foreach (var b in bytes) sb.Append(Alphabet[b % Alphabet.Length]);
        return sb.ToString();
    }
}
