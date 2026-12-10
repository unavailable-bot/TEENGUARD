using System.Security.Cryptography;

namespace TeenGuard.Core.Security;

public sealed record PasswordDigest(
    string Algorithm,
    int Iterations,
    byte[] Salt,
    byte[] Hash);

public static class PasswordHasher
{
    public const int MinPasswordLength = 12;

    public const int MaxPasswordLength = 128;

    public const int Iterations = 600_000;

    public const string Algorithm =
        "PBKDF2-SHA256";

    private const int SaltSize = 16;

    private const int HashSize = 32;

    public static void ValidatePassword(
        string? password)
    {
        if (string.IsNullOrWhiteSpace(password) ||
            password.Length < MinPasswordLength ||
            password.Length > MaxPasswordLength)
        {
            throw new ArgumentException(
                $"Пароль должен содержать от " +
                $"{MinPasswordLength} до " +
                $"{MaxPasswordLength} символов.");
        }
    }

    public static PasswordDigest Create(
        string password)
    {
        ValidatePassword(password);

        byte[] salt =
            RandomNumberGenerator.GetBytes(
                SaltSize);

        byte[] hash =
            Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSize);

        return new PasswordDigest(
            Algorithm,
            Iterations,
            salt,
            hash);
    }

    public static bool IsValidDigest(
        PasswordDigest? digest)
    {
        return digest is not null &&
               digest.Algorithm == Algorithm &&
               digest.Iterations == Iterations &&
               digest.Salt is { Length: SaltSize } &&
               digest.Hash is { Length: HashSize };
    }

    public static bool Verify(
        string? password,
        PasswordDigest digest)
    {
        if (!IsValidDigest(digest))
        {
            return false;
        }

        if (string.IsNullOrEmpty(password) ||
            password.Length > MaxPasswordLength)
        {
            return false;
        }

        byte[] calculatedHash =
            Rfc2898DeriveBytes.Pbkdf2(
                password,
                digest.Salt,
                digest.Iterations,
                HashAlgorithmName.SHA256,
                HashSize);

        try
        {
            return CryptographicOperations
                .FixedTimeEquals(
                    calculatedHash,
                    digest.Hash);
        }
        finally
        {
            CryptographicOperations
                .ZeroMemory(calculatedHash);
        }
    }
}