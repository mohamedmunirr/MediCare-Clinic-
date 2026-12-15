using System.Security.Cryptography;
using MediCare.Services.Contracts.Common;

namespace MediCare.Services.Fakes;

// Development-only account data used by the temporary fake Login/Sign Up pages.
// Passwords are salted and hashed even in the demo store; this is not a replacement for Identity.
public sealed record FakeAccountRecord(
    string UserId,
    string FullName,
    string Email,
    string Phone,
    string Role,
    string PasswordHash,
    int? PatientId = null,
    int? DoctorId = null,
    string? LicenseNumber = null);

public static class FakePasswordHasher
{
    private const int Iterations = 120_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"v1.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(storedHash)) return false;

        var parts = storedHash.Split('.', 3);
        if (parts.Length != 3 || parts[0] != "v1") return false;

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var expected = Convert.FromBase64String(parts[2]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
