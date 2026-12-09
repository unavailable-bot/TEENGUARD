using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using TeenGuard.App.Models;

namespace TeenGuard.App.Services;

public sealed class ApplicationCatalogService
{
    private const string AppPathsKey =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";

    public Task<IReadOnlyList<CatalogEntry>> LoadAsync()
    {
        return RunStaAsync<IReadOnlyList<CatalogEntry>>(
            DiscoverApplications);
    }

    public Task<CatalogEntry?> ReadExecutableAsync(
        string filePath)
    {
        return RunStaAsync(() =>
            CreateEntry(
                filePath,
                null,
                "Ручное добавление"));
    }

    // ==================== DISCOVERY ====================

    private IReadOnlyList<CatalogEntry> DiscoverApplications()
    {
        var applications =
            new Dictionary<string, CatalogEntry>(
                StringComparer.OrdinalIgnoreCase);

        DiscoverRegistryApplications(applications);

        DiscoverStartMenuApplications(applications);

        return applications.Values
            .OrderBy(x => x.Name,
                StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.FilePath,
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    // ==================== REGISTRY ====================

    private static void DiscoverRegistryApplications(
        Dictionary<string, CatalogEntry> applications)
    {
        RegistryHive[] hives =
        [
            RegistryHive.CurrentUser,
            RegistryHive.LocalMachine
        ];

        RegistryView[] views =
            Environment.Is64BitOperatingSystem
                ?
                [
                    RegistryView.Registry64,
                    RegistryView.Registry32
                ]
                :
                [
                    RegistryView.Registry32
                ];

        foreach (RegistryHive hive in hives)
        {
            foreach (RegistryView view in views)
            {
                ReadRegistryView(
                    hive,
                    view,
                    applications);
            }
        }
    }

    private static void ReadRegistryView(
        RegistryHive hive,
        RegistryView view,
        Dictionary<string, CatalogEntry> applications)
    {
        try
        {
            using RegistryKey baseKey =
                RegistryKey.OpenBaseKey(hive, view);

            using RegistryKey? appPaths =
                baseKey.OpenSubKey(
                    AppPathsKey,
                    writable: false);

            if (appPaths is null)
                return;

            foreach (string subKeyName
                     in appPaths.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? appKey =
                        appPaths.OpenSubKey(
                            subKeyName,
                            writable: false);

                    string? path =
                        appKey?.GetValue(null) as string;

                    TryAdd(
                        applications,
                        path,
                        null,
                        "App Paths");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(
                        $"[Catalog] Registry entry: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[Catalog] Registry source: {ex.Message}");
        }
    }

    // ==================== START MENU ====================

    private static void DiscoverStartMenuApplications(
        Dictionary<string, CatalogEntry> applications)
    {
        string[] folders =
        [
            Environment.GetFolderPath(
                Environment.SpecialFolder.Programs),

            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonPrograms)
        ];

        object? shell = null;

        try
        {
            Type? shellType =
                Type.GetTypeFromProgID("WScript.Shell");

            if (shellType is null)
                return;

            shell = Activator.CreateInstance(shellType);

            if (shell is null)
                return;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip =
                    FileAttributes.ReparsePoint
            };

            foreach (string folder in folders.Distinct(
                         StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(folder) ||
                    !Directory.Exists(folder))
                {
                    continue;
                }

                try
                {
                    foreach (string shortcutPath
                             in Directory.EnumerateFiles(
                                 folder,
                                 "*.lnk",
                                 options))
                    {
                        ReadShortcut(
                            shell,
                            shortcutPath,
                            applications);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(
                        $"[Catalog] Start menu: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[Catalog] Shell: {ex.Message}");
        }
        finally
        {
            ReleaseComObject(shell);
        }
    }

    private static void ReadShortcut(
        object shell,
        string shortcutPath,
        Dictionary<string, CatalogEntry> applications)
    {
        object? shortcut = null;

        try
        {
            shortcut =
                ((dynamic)shell).CreateShortcut(shortcutPath);

            if (shortcut is null)
                return;

            string? targetPath =
                (string?)((dynamic)shortcut).TargetPath;

            string name =
                Path.GetFileNameWithoutExtension(
                    shortcutPath);

            TryAdd(
                applications,
                targetPath,
                name,
                "Меню Пуск");
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[Catalog] Shortcut: {ex.Message}");
        }
        finally
        {
            ReleaseComObject(shortcut);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null &&
            Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }

    // ==================== APPLICATION METADATA ====================

    private static void TryAdd(
        Dictionary<string, CatalogEntry> applications,
        string? filePath,
        string? preferredName,
        string source)
    {
        string? normalizedPath =
            NormalizeExecutablePath(filePath);

        if (normalizedPath is null)
            return;

        if (applications.ContainsKey(normalizedPath))
            return;

        CatalogEntry? application = CreateEntry(
            normalizedPath,
            preferredName,
            source);

        if (application is not null)
        {
            applications.TryAdd(
                normalizedPath,
                application);
        }
    }

    private static CatalogEntry? CreateEntry(
        string? filePath,
        string? preferredName,
        string source)
    {
        string? normalizedPath =
            NormalizeExecutablePath(filePath);

        if (normalizedPath is null)
            return null;

        string name = FirstNonEmpty(
            preferredName,
            Path.GetFileNameWithoutExtension(
                normalizedPath));

        string publisher = "Не указан";

        try
        {
            FileVersionInfo info =
                FileVersionInfo.GetVersionInfo(
                    normalizedPath);

            name = FirstNonEmpty(
                preferredName,
                info.FileDescription,
                info.ProductName,
                name);

            publisher = FirstNonEmpty(
                info.CompanyName,
                publisher);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[Catalog] Metadata: {ex.Message}");
        }

        return new CatalogEntry(
            name,
            normalizedPath,
            publisher,
            source,
            ApplicationIconService.GetIcon(
                normalizedPath));
    }

    private static string? NormalizeExecutablePath(
        string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        try
        {
            string expanded =
                Environment.ExpandEnvironmentVariables(
                    filePath.Trim().Trim('"'));

            if (!Path.IsPathFullyQualified(expanded))
                return null;

            string fullPath =
                Path.GetFullPath(expanded);

            if (!string.Equals(
                    Path.GetExtension(fullPath),
                    ".exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // Only ordinary local drive paths.

            if (fullPath.Length < 3 ||
                fullPath[1] != ':' ||
                fullPath[2] != '\\')
            {
                return null;
            }

            string? root = Path.GetPathRoot(fullPath);

            if (string.IsNullOrEmpty(root))
                return null;

            DriveType driveType =
                new DriveInfo(root).DriveType;

            if (driveType != DriveType.Fixed &&
                driveType != DriveType.Removable)
            {
                return null;
            }

            return File.Exists(fullPath)
                ? fullPath
                : null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[Catalog] Invalid path: {ex.Message}");

            return null;
        }
    }

    private static string FirstNonEmpty(
        params string?[] values)
    {
        return values
                   .FirstOrDefault(x =>
                       !string.IsNullOrWhiteSpace(x))
                   ?.Trim()
               ?? "Unknown";
    }

    // ==================== BACKGROUND STA THREAD ====================

    private static Task<T> RunStaAsync<T>(
        Func<T> action)
    {
        var completion =
            new TaskCompletionSource<T>(
                TaskCreationOptions
                    .RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            try
            {
                completion.TrySetResult(action());
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "TeenGuard.Catalog"
        };

        thread.SetApartmentState(ApartmentState.STA);

        thread.Start();

        return completion.Task;
    }
}