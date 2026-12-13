using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using TeenGuard.Core.Enforcement;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _enforcementPreviewRunning;

    private async void EnforcementPreview_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_canEdit ||
            _closing ||
            _closed ||
            _dayChanging ||
            _enforcementPreviewRunning ||
            _applicationStore is null)
        {
            return;
        }

        string? token = _sessionToken;

        _enforcementPreviewRunning = true;

        EnforcementPreviewButton.IsEnabled = false;

        EnforcementPreviewText.Text =
            "Проверка плана ограничений...";

        try
        {
            DateTime localNow = DateTime.Now;

            // Capture WPF data on the dispatcher.

            StoredApplication[] snapshot =
                _viewModel.Applications
                    .Select(app => app.CaptureState())
                    .ToArray();

            // Evaluate the immutable snapshot
            // outside the dispatcher.

            EnforcementPreview preview =
                await Task.Run(() =>
                    EnforcementPlanner.Build(
                        snapshot,
                        localNow));

            if (_closed ||
                _closing ||
                !_canEdit ||
                _sessionToken != token)
            {
                return;
            }

            if (!preview.IsReady)
            {
                EnforcementPreviewText.Text =
                    "План не сформирован: " +
                    preview.Error;

                return;
            }

            string[] restrictedNames =
                preview.Items
                    .Where(x =>
                        x.Intent ==
                        EnforcementIntent.WouldRestrictLaunch)
                    .Take(10)
                    .Select(x => x.Name)
                    .ToArray();

            EnforcementPreviewText.Text =
                $"PREVIEW · {preview.EvaluatedAt:HH:mm:ss}\n" +

                $"Разрешено: {preview.AllowedCount}\n" +

                $"Требуют ограничения: " +
                $"{preview.RestrictedCount}\n" +

                (restrictedNames.Length > 0
                    ? string.Join(
                        ", ",
                        restrictedNames) + "\n"
                    : string.Empty) +

                "Системные политики не изменены.";
        }
        catch (Exception ex)
        {
            if (!_closed && !_closing && _canEdit)
            {
                EnforcementPreviewText.Text =
                    $"Ошибка формирования плана: {ex.Message}";
            }
        }
        finally
        {
            _enforcementPreviewRunning = false;

            if (!_closed)
            {
                EnforcementPreviewButton.IsEnabled =
                    _canEdit && !_closing;
            }
        }
    }
}