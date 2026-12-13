using System.Text.Json;

namespace TeenGuard.Core.Persistence;

public sealed record BackupSettings(
    int IntervalMinutes = 1,
    int CopiesPerDirectory = 5)
{
    public static readonly int[] IntervalOptions =
        [1, 2, 5, 10, 15, 30];

    public static readonly int[] RetentionOptions =
        [3, 5, 10, 20, 30];

    public void Validate()
    {
        if (!IntervalOptions.Contains(IntervalMinutes))
        {
            throw new ArgumentException(
                "Недопустимый интервал резервирования.");
        }

        if (!RetentionOptions.Contains(CopiesPerDirectory))
        {
            throw new ArgumentException(
                "Недопустимое количество копий.");
        }
    }
}

public static class BackupSettingsStore
{
    public static BackupSettings Load(string path)
    {
        try
        {
            string json = File.ReadAllText(path);

            BackupSettings settings =
                JsonSerializer.Deserialize<BackupSettings>(json)
                ?? throw new InvalidDataException(
                    "Настройки резервирования пусты.");

            settings.Validate();

            return settings;
        }
        catch (FileNotFoundException)
        {
            return new BackupSettings();
        }
        catch (DirectoryNotFoundException)
        {
            return new BackupSettings();
        }
    }

    public static void Save(
        string path,
        BackupSettings settings)
    {
        settings.Validate();

        Directory.CreateDirectory(
            Path.GetDirectoryName(
                Path.GetFullPath(path))!);

        string temporary =
            path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(
                settings,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                });

            using (var stream = new FileStream(
                       temporary,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None))
            {
                stream.Write(data);

                stream.Flush(flushToDisk: true);
            }

            File.Move(
                temporary,
                path,
                overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}