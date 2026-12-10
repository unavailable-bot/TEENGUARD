using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TeenGuard.App.Services;

public static class ForegroundApplication
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(
        IntPtr window,
        out uint processId);

    public static string? GetExecutablePath()
    {
        try
        {
            IntPtr window = GetForegroundWindow();

            if (window == IntPtr.Zero)
                return null;

            GetWindowThreadProcessId(
                window,
                out uint processId);

            if (processId == 0 ||
                processId > int.MaxValue ||
                processId == Environment.ProcessId)
            {
                return null;
            }

            using Process process =
                Process.GetProcessById(
                    (int)processId);

            using Process current =
                Process.GetCurrentProcess();

            if (process.SessionId != current.SessionId)
            {
                return null;
            }

            return process.MainModule?.FileName;
        }
        catch (Exception)
        {
            return null;
        }
    }
}