using System.Security.Cryptography;
using System.Text.Json;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Security;

namespace TeenGuard.Service;

public sealed record StoredProfile(
    ProfileInfo Info,
    PasswordDigest? Credential,
    LoginAttemptState Attempts);

public sealed record ProfileState(
    int SchemaVersion,
    List<StoredProfile> Profiles,
    byte[]? OwnerRecoveryHash = null,
    LoginAttemptState? RecoveryAttempts = null);

public sealed class ProfileStore
{
    private const int MaxFileSize = 64 * 1024;

    public const int MaxAdditionalParents = 8;

    private static readonly JsonSerializerOptions
        JsonOptions = new()
        {
            WriteIndented = true
        };

    private readonly string _directory =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder
                    .LocalApplicationData),
            "TeenGuard",
            "Development");

    private string FilePath =>
        Path.Combine(
            _directory,
            "profiles.dat");

    private string LegacyFilePath =>
        Path.Combine(
            _directory,
            "profiles.json");

    public ProfileState? Load()
    {
        byte[] encrypted;

        try
        {
            encrypted = ReadBoundedFile(
                FilePath,
                MaxFileSize + 4096);
        }
        catch (FileNotFoundException)
        {
            return MigrateLegacy();
        }
        catch (DirectoryNotFoundException)
        {
            return MigrateLegacy();
        }

        byte[] plaintext = ProtectedData.Unprotect(
            encrypted,
            optionalEntropy: null,
            scope: DataProtectionScope.CurrentUser);

        try
        {
            return DeserializeState(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                plaintext);
        }
    }

    private ProfileState? MigrateLegacy()
    {
        byte[] plaintext;

        try
        {
            plaintext = ReadBoundedFile(
                LegacyFilePath,
                MaxFileSize);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }

        try
        {
            ProfileState state =
                DeserializeState(plaintext);

            Save(state, overwrite: false);

            // Verify encrypted storage before removing
            // the old development file.

            ProfileState? verified = Load();

            if (verified is null)
            {
                throw new InvalidDataException(
                    "Миграция не подтверждена.");
            }

            File.Delete(LegacyFilePath);

            return verified;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                plaintext);
        }
    }

    private static ProfileState DeserializeState(
        byte[] plaintext)
    {
        if (plaintext.Length <= 0 ||
            plaintext.Length > MaxFileSize)
        {
            throw new InvalidDataException(
                "Некорректный размер конфигурации.");
        }

        ProfileState? state =
            JsonSerializer.Deserialize<ProfileState>(
                plaintext,
                JsonOptions);

        if (state is null)
        {
            throw new InvalidDataException(
                "Файл профилей пуст.");
        }

        Validate(state);

        return state;
    }

    private static byte[] ReadBoundedFile(
        string path,
        int maxSize)
    {
        using FileStream stream =
            File.OpenRead(path);

        if (stream.Length <= 0 ||
            stream.Length > maxSize)
        {
            throw new InvalidDataException(
                "Некорректный размер файла.");
        }

        byte[] result =
            new byte[checked((int)stream.Length)];

        stream.ReadExactly(result);

        return result;
    }

    public void Save(
        ProfileState state,
        bool overwrite)
    {
        Validate(state);

        Directory.CreateDirectory(
            _directory);

        string temporaryPath =
            Path.Combine(
                _directory,
                $"{Guid.NewGuid():N}.tmp");

        try
        {
            byte[] plaintext =
                JsonSerializer.SerializeToUtf8Bytes(
                    state,
                    JsonOptions);

            byte[] data;

            try
            {
                if (plaintext.Length > MaxFileSize)
                {
                    throw new InvalidDataException(
                        "Превышен размер хранилища.");
                }

                data = ProtectedData.Protect(
                    plaintext,
                    optionalEntropy: null,
                    scope: DataProtectionScope.CurrentUser);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(
                    plaintext);
            }

            if (data.Length > MaxFileSize + 4096)
            {
                throw new InvalidDataException(
                    "Превышен размер зашифрованного файла.");
            }

            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None))
            {
                stream.Write(data);

                stream.Flush(flushToDisk: true);
            }

            File.Move(
                temporaryPath,
                FilePath,
                overwrite);
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static void Validate(
        ProfileState state)
    {
        if (state.OwnerRecoveryHash is not null &&
            state.OwnerRecoveryHash.Length != 32)
        {
            throw new InvalidDataException(
                "Некорректный хеш резервного ключа.");
        }

        if (state.RecoveryAttempts is { } recovery &&
            (recovery.FailedAttempts < 0 ||
             recovery.FailedAttempts >
                 LoginAttemptPolicy.MaximumTrackedAttempts))
        {
            throw new InvalidDataException(
                "Некорректный счётчик восстановления.");
        }

        if (state.SchemaVersion != 1 ||
            state.Profiles is null ||
            state.Profiles.Count < 2 ||
            state.Profiles.Count >
                MaxAdditionalParents + 2)
        {
            throw new InvalidDataException(
                "Некорректная структура профилей.");
        }

        var ids = new HashSet<Guid>();

        foreach (StoredProfile profile
                 in state.Profiles)
        {
            if (profile is null ||
                profile.Info is null ||
                profile.Attempts is null)
            {
                throw new InvalidDataException(
                    "Некорректная запись профиля.");
            }

            ProfileInfo info = profile.Info;

            if (info.Id == Guid.Empty ||
                !ids.Add(info.Id) ||
                string.IsNullOrWhiteSpace(
                    info.DisplayName) ||
                info.DisplayName.Length > 50 ||
                info.DisplayName.Any(char.IsControl))
            {
                throw new InvalidDataException(
                    "Некорректные данные профиля.");
            }

            if (!Enum.IsDefined(info.Role))
            {
                throw new InvalidDataException(
                    "Некорректная роль профиля.");
            }

            if (profile.Attempts.FailedAttempts < 0 ||
                profile.Attempts.FailedAttempts >
                    LoginAttemptPolicy
                        .MaximumTrackedAttempts)
            {
                throw new InvalidDataException(
                    "Некорректный счётчик попыток.");
            }

            if (info.Role == ProfileRole.Child)
            {
                if (profile.Credential is not null)
                {
                    throw new InvalidDataException(
                        "Child не должен иметь пароль.");
                }
            }
            else if (!PasswordHasher.IsValidDigest(
                         profile.Credential))
            {
                throw new InvalidDataException(
                    "Некорректные данные авторизации.");
            }
        }

        if (state.Profiles.Count(p =>
                p.Info.Role == ProfileRole.Owner) != 1 ||
            state.Profiles.Count(p =>
                p.Info.Role == ProfileRole.Child) != 1)
        {
            throw new InvalidDataException(
                "Должен существовать один Owner " +
                "и один Child.");
        }
    }
}