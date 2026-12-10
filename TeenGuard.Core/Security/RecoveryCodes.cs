using System.Security.Cryptography;

namespace TeenGuard.Core.Security;

public static class RecoveryCodes
{
    public const int CodeLength = 64;

    public static (string Code, byte[] Hash) Create()
    {
        byte[] secret =
            RandomNumberGenerator.GetBytes(32);

        try
        {
            return (
                Convert.ToHexString(secret),
                SHA256.HashData(secret));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                secret);
        }
    }

    public static bool Verify(
        string? code,
        byte[]? expectedHash)
    {
        if (expectedHash is not { Length: 32 } ||
            string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        string normalized = code.Trim();

        if (normalized.Length != CodeLength)
            return false;

        byte[] secret;

        try
        {
            secret =
                Convert.FromHexString(normalized);
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] calculated =
            SHA256.HashData(secret);

        try
        {
            return CryptographicOperations
                .FixedTimeEquals(
                    calculated,
                    expectedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                calculated);

            CryptographicOperations.ZeroMemory(
                secret);
        }
    }
}