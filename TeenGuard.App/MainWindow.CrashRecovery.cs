using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _runMarkerStarted;

    private async Task<bool>
        InitializeStorageWithRunMarkerAsync()
    {
        bool previousSessionIncomplete = false;

        try
        {
            previousSessionIncomplete =
                await Task.Run(() =>
                    RunRecoveryMarker.Begin(
                        StoragePaths.RunMarkerPath));

            _runMarkerStarted = true;
        }
        catch (Exception ex)
        {
            RunRecoveryStatusText.Text =
                "Диагностика предыдущей сессии недоступна.";

            RunRecoveryStatusText.Visibility =
                Visibility.Visible;

            Debug.WriteLine(
                $"[TeenGuard.CrashRecovery] {ex}");
        }

        bool initialized =
            await InitializeStorageAsync();

        if (previousSessionIncomplete)
        {
            RunRecoveryStatusText.Text =
                initialized

                    ? "Предыдущая сессия завершилась " +
                      "некорректно. Сохранённые данные загружены."

                    : "Предыдущая сессия завершилась " +
                      "некорректно. Требуется проверка хранилища.";

            RunRecoveryStatusText.Visibility =
                Visibility.Visible;
        }

        return initialized;
    }

    private async Task CompleteRunMarkerAsync()
    {
        if (!_runMarkerStarted)
            return;

        try
        {
            await Task.Run(() =>
                RunRecoveryMarker.Complete(
                    StoragePaths.RunMarkerPath));

            _runMarkerStarted = false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[TeenGuard.CrashRecovery] {ex}");
        }
    }
}