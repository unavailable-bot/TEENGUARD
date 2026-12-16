using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace TeenGuard.App.Services;

public enum GracefulShutdownResult
{
    Exited,
    CloseRequested,
    TargetChanged,
    TargetNotSupported,
    AlreadyRequested
}

public static class GracefulShutdownService
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(
        IntPtr window,
        out uint processId);

    public static Task<GracefulShutdownResult> RequestAsync(
        string expectedPath,
        CancellationToken cancellationToken = default,
        Func<int, long, bool>? claim = null)
    {
        return Task.Run(
            () => RequestCoreAsync(
                expectedPath,
                cancellationToken,
                claim),
            cancellationToken);
    }

    private static async Task<GracefulShutdownResult>
        RequestCoreAsync(
            string expectedPath,
            CancellationToken cancellationToken,
            Func<int, long, bool>? claim)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Path.IsPathFullyQualified(expectedPath))
        {
            return GracefulShutdownResult.TargetNotSupported;
        }

        IntPtr window = GetForegroundWindow();

        if (window == IntPtr.Zero)
        {
            return GracefulShutdownResult.TargetChanged;
        }

        GetWindowThreadProcessId(
            window,
            out uint processId);

        if (processId == 0 ||
            processId > int.MaxValue ||
            processId == Environment.ProcessId)
        {
            return GracefulShutdownResult.TargetNotSupported;
        }

        using Process process =
            Process.GetProcessById((int)processId);

        using Process current =
            Process.GetCurrentProcess();

        if (process.SessionId != current.SessionId)
        {
            return GracefulShutdownResult.TargetNotSupported;
        }

        string? actualPath =
            process.MainModule?.FileName;

        if (string.IsNullOrWhiteSpace(actualPath) ||
            !string.Equals(
                Path.GetFullPath(actualPath),
                Path.GetFullPath(expectedPath),
                StringComparison.OrdinalIgnoreCase))
        {
            return GracefulShutdownResult.TargetChanged;
        }

        // Do not target Windows system applications.

        string windowsDirectory =
            Environment.GetFolderPath(
                Environment.SpecialFolder.Windows);

        if (string.IsNullOrWhiteSpace(windowsDirectory) ||
            actualPath.StartsWith(
                windowsDirectory + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
        {
            return GracefulShutdownResult.TargetNotSupported;
        }

        process.Refresh();

        if (process.HasExited)
        {
            return GracefulShutdownResult.Exited;
        }

        // Confirm that the foreground window
        // still belongs to the expected application.

        if (GetForegroundWindow() != window ||
            process.MainWindowHandle != window)
        {
            return GracefulShutdownResult.TargetChanged;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (claim is not null &&
            !claim(
        process.Id,
        process.StartTime.ToUniversalTime().Ticks))
        {
            return GracefulShutdownResult.AlreadyRequested;
        }

        cancellationToken.ThrowIfCancellationRequested();

        bool requested = process.CloseMainWindow();

        if (!requested)
        {
            return GracefulShutdownResult.TargetNotSupported;
        }

        // Wait asynchronously for normal application exit.

        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await process.WaitForExitAsync(
                timeout.Token);

            return GracefulShutdownResult.Exited;
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            return GracefulShutdownResult.CloseRequested;
        }
    }
}