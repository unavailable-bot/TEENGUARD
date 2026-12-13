using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App.Services;

public sealed record AppLockerDiagnosticResult(
    string ServiceStatus,
    AppLockerPolicySummary Policy,
    DateTimeOffset CheckedAt)
{
    public bool IsIdentityRunning =>
        string.Equals(
            ServiceStatus,
            "Running",
            StringComparison.OrdinalIgnoreCase);
}

public static class AppLockerDiagnostics
{
    private static readonly TimeSpan Timeout =
        TimeSpan.FromSeconds(20);

    private const string DiagnosticScript = """
        $ErrorActionPreference = 'Stop'

        [Console]::OutputEncoding =
            [System.Text.UTF8Encoding]::new($false)

        $service = Get-Service -Name AppIDSvc

        $policy = Get-AppLockerPolicy -Effective -Xml

        $result = [PSCustomObject]@{
            ServiceStatus = [string]$service.Status
            PolicyXml = [string]$policy
        }

        $result | ConvertTo-Json -Compress
        """;

    public static async Task<AppLockerDiagnosticResult>
        ReadAsync(
            CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "AppLocker доступен только в Windows.");
        }

        string executable = Path.Combine(
            Environment.SystemDirectory,
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");

        if (!File.Exists(executable))
        {
            throw new FileNotFoundException(
                "Windows PowerShell не найден.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,

            UseShellExecute = false,

            RedirectStandardOutput = true,

            RedirectStandardError = true,

            StandardOutputEncoding = Encoding.UTF8,

            StandardErrorEncoding = Encoding.UTF8,

            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-NoLogo");

        startInfo.ArgumentList.Add("-NoProfile");

        startInfo.ArgumentList.Add("-NonInteractive");

        startInfo.ArgumentList.Add("-Command");

        startInfo.ArgumentList.Add(DiagnosticScript);

        using var process = new Process
        {
            StartInfo = startInfo
        };

        using var timeout =
            CancellationTokenSource
                .CreateLinkedTokenSource(
                    cancellationToken);

        timeout.CancelAfter(Timeout);

        if (!process.Start())
        {
            throw new InvalidOperationException(
                "Не удалось запустить диагностику AppLocker.");
        }

        Task<string> outputTask =
            process.StandardOutput.ReadToEndAsync();

        Task<string> errorTask =
            process.StandardError.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(
                timeout.Token)
                .ConfigureAwait(false);

            string output =
                await outputTask
                    .WaitAsync(timeout.Token)
                    .ConfigureAwait(false);

            string error =
                await errorTask
                    .WaitAsync(timeout.Token)
                    .ConfigureAwait(false);

            if (process.ExitCode != 0)
            {
                Debug.WriteLine(
                    $"[TeenGuard.AppLocker] {error}");

                throw new InvalidOperationException(
                    "Не удалось прочитать политику AppLocker. " +
                    $"Код завершения: {process.ExitCode}.");
            }

            using JsonDocument json =
                JsonDocument.Parse(output);

            string serviceStatus =
                json.RootElement
                    .GetProperty("ServiceStatus")
                    .GetString()
                ?? "Unknown";

            string xml =
                json.RootElement
                    .GetProperty("PolicyXml")
                    .GetString()
                ?? throw new InvalidDataException(
                    "Windows вернула пустую политику.");

            AppLockerPolicySummary policy =
                AppLockerPolicyParser.Parse(xml);

            return new AppLockerDiagnosticResult(
                serviceStatus,
                policy,
                DateTimeOffset.Now);
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                "Превышено время диагностики AppLocker.");
        }
        finally
        {
            // Clean up only the diagnostic process
            // started by this method.

            if (!process.HasExited)
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                }
            }
        }
    }
}