using System.Text.Json;
using TeenGuard.Core.Contracts;

namespace TeenGuard.Service;

public sealed class SetupDraftStore
{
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
            "setup-draft.json");

    public async Task<SetupDraft?> GetAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            using FileStream stream =
                File.OpenRead(FilePath);

            if (stream.Length <= 0 ||
                stream.Length >
                    PipeProtocol.MaxPayloadBytes)
            {
                throw new InvalidDataException(
                    "Некорректный файл конфигурации.");
            }

            SetupDraft? draft =
                await JsonSerializer
                    .DeserializeAsync<SetupDraft>(
                        stream,
                        cancellationToken:
                            cancellationToken);

            if (draft is null)
            {
                throw new InvalidDataException(
                    "Конфигурация пуста.");
            }

            return draft.Normalize();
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

    public async Task<bool> TrySaveAsync(
        SetupDraft draft,
        CancellationToken cancellationToken)
    {
        SetupDraft normalized = draft.Normalize();

        if (await GetAsync(cancellationToken)
            is not null)
        {
            return false;
        }

        Directory.CreateDirectory(_directory);

        string temporaryPath =
            Path.Combine(
                _directory,
                $"{Guid.NewGuid():N}.tmp");

        try
        {
            byte[] data =
                JsonSerializer.SerializeToUtf8Bytes(
                    normalized,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    });

            await File.WriteAllBytesAsync(
                temporaryPath,
                data,
                cancellationToken);

            cancellationToken
                .ThrowIfCancellationRequested();

            // Do not overwrite an existing draft.

            File.Move(
                temporaryPath,
                FilePath,
                overwrite: false);

            return true;
        }
        catch (IOException)
            when (File.Exists(FilePath))
        {
            return false;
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
}