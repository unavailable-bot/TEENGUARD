namespace TeenGuard.Core.Persistence;

public static class RunRecoveryMarker
{
    public static bool Begin(string path)
    {
        string fullPath = Path.GetFullPath(path);

        Directory.CreateDirectory(
            Path.GetDirectoryName(fullPath)!);

        try
        {
            using var stream = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None);

            stream.WriteByte(1);

            stream.Flush(flushToDisk: true);

            // Normal startup.
            return false;
        }
        catch (IOException) when (File.Exists(fullPath))
        {
            // The previous session was not
            // marked as successfully completed.
            return true;
        }
    }

    public static void Complete(string path)
    {
        File.Delete(path);
    }
}