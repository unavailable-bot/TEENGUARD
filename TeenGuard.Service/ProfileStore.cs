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
    List<StoredProfile> Profiles);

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
            "profiles.json");

    public ProfileState? Load()
    {
        try
        {
            using FileStream stream =
                File.OpenRead(FilePath);

            if (stream.Length <= 0 ||
                stream.Length > MaxFileSize)
            {
                throw new InvalidDataException(
                    "Некорректный размер файла профилей.");
            }

            ProfileState? state =
                JsonSerializer.Deserialize<ProfileState>(
                    stream,
                    JsonOptions);

            if (state is null)
            {
                throw new InvalidDataException(
                    "Файл профилей пуст.");
            }

            Validate(state);

            return state;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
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
            byte[] data =
                JsonSerializer.SerializeToUtf8Bytes(
                    state,
                    JsonOptions);

            if (data.Length > MaxFileSize)
            {
                throw new InvalidDataException(
                    "Превышен размер хранилища.");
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