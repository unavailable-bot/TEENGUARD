using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App.Services;

public sealed record LaunchPolicyResult(
    string FilePath,
    string WindowsUser,
    string WindowsDecision,
    string ServiceStatus,
    AppLockerPolicySummary Policy);

public static class LaunchPolicyDiagnostics
{
    private const string Script = """
        $ErrorActionPreference = 'Stop'

        [Console]::OutputEncoding =
            [System.Text.UTF8Encoding]::new($false)

        $path = $env:TG_TEST_PATH
        $user = $env:TG_TEST_USER

        if ([string]::IsNullOrWhiteSpace($user))
        {
            $user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
        }

        $policy = Get-AppLockerPolicy -Effective

        $results = @(
            Test-AppLockerPolicy `
                -PolicyObject $policy `
                -Path $path `
                -User $user
        )

        if ($results.Count -ne 1)
        {
            throw 'Unexpected policy evaluation result.'
        }

        $result = $results[0]

        [PSCustomObject]@{
            FilePath = [string]$result.FilePath
            WindowsUser = $user
            WindowsDecision = [string]$result.PolicyDecision
            ServiceStatus = [string](Get-Service AppIDSvc).Status
            PolicyXml = [string](Get-AppLockerPolicy -Effective -Xml)
        } | ConvertTo-Json -Compress
        """;

    public static async Task<LaunchPolicyResult> ReadAsync(
        string filePath,
        string windowsUser,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        if (!Path.IsPathFullyQualified(filePath) ||
            !string.Equals(
                Path.GetExtension(filePath),
                ".exe",
                StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(filePath))
        {
            throw new ArgumentException(
                "Необходимо выбрать существующий EXE.");
        }

        string powershell = Path.Combine(
            Environment.SystemDirectory,
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");

        var startInfo = new ProcessStartInfo
        {
            FileName = powershell,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        startInfo.ArgumentList.Add("-NoLogo");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(Script);

        startInfo.Environment["TG_TEST_PATH"] =
            Path.GetFullPath(filePath);

        startInfo.Environment["TG_TEST_USER"] =
            windowsUser.Trim();

        using var process = new Process
        {
            StartInfo = startInfo
        };

        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        if (!process.Start())
        {
            throw new InvalidOperationException(
                "Не удалось запустить диагностику.");
        }

        Task<string> outputTask =
            process.StandardOutput.ReadToEndAsync();

        Task<string> errorTask =
            process.StandardError.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(timeout.Token)
                .ConfigureAwait(false);

            string output = await outputTask
                .WaitAsync(timeout.Token)
                .ConfigureAwait(false);

            string error = await errorTask
                .WaitAsync(timeout.Token)
                .ConfigureAwait(false);

            if (process.ExitCode != 0)
            {
                Debug.WriteLine(
                    $"[TeenGuard.LaunchPolicy] {error}");

                throw new InvalidOperationException(
                    "Windows не смогла оценить запуск EXE.");
            }

            using JsonDocument document =
                JsonDocument.Parse(output);

            JsonElement root = document.RootElement;

            string ReadString(string name) =>
                root.GetProperty(name).GetString()
                ?? throw new InvalidDataException(
                    $"Отсутствует поле {name}.");

            return new LaunchPolicyResult(
                ReadString("FilePath"),
                ReadString("WindowsUser"),
                ReadString("WindowsDecision"),
                ReadString("ServiceStatus"),
                AppLockerPolicyParser.Parse(
                    ReadString("PolicyXml")));
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                "Превышено время проверки политики.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                }
                catch (System.ComponentModel.Win32Exception)
                {
                }
            }
        }
    }
}