using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using TeenGuard.App.Services;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _appLockerDiagnosticRunning;

    private async void AppLockerDiagnostic_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_canEdit ||
            _closed ||
            _closing ||
            _appLockerDiagnosticRunning)
        {
            return;
        }

        string? token = _sessionToken;

        _appLockerDiagnosticRunning = true;

        AppLockerDiagnosticButton.IsEnabled = false;

        AppLockerStatusText.Text =
            "Чтение системной политики AppLocker...";

        AppLockerStatusText.Foreground =
            (Brush)FindResource("MutedBrush");

        try
        {
            AppLockerDiagnosticResult result =
                await Task.Run(() =>
                    AppLockerDiagnostics.ReadAsync());

            if (_closed ||
                _closing ||
                !_canEdit ||
                _sessionToken != token)
            {
                return;
            }

            ApplyAppLockerDiagnostic(result);
        }
        catch (Exception ex)
        {
            if (!_closed &&
                !_closing &&
                _canEdit &&
                _sessionToken == token)
            {
                AppLockerStatusText.Text =
                    "AppLocker: UNAVAILABLE\n" +
                    ex.Message;

                AppLockerStatusText.Foreground =
                    (Brush)FindResource("BlushedBrick");
            }
        }
        finally
        {
            _appLockerDiagnosticRunning = false;

            if (!_closed && !_closing)
            {
                AppLockerDiagnosticButton.IsEnabled =
                    _canEdit;
            }
        }
    }

    private void ApplyAppLockerDiagnostic(
        AppLockerDiagnosticResult result)
    {
        string description =
            result.Policy.State switch
            {
                AppLockerPolicyState.NotConfigured =>
                    "Правила EXE отсутствуют.",

                AppLockerPolicyState.AuditOnly =>
                    "Правила работают в режиме аудита.",

                AppLockerPolicyState.EnforcedPolicy =>
                    "Обнаружена политика применения правил.",

                _ =>
                    "Неизвестное состояние политики."
            };

        string serviceWarning =
            result.IsIdentityRunning

                ? string.Empty

                : "\nApplication Identity не запущена.";

        AppLockerStatusText.Text =
            $"AppLocker: {result.Policy.StatusCode}\n" +

            $"AppIDSvc: {result.ServiceStatus}\n" +

            $"Режим XML: {result.Policy.RawMode}\n" +

            $"Правил EXE: {result.Policy.RuleCount}\n" +

            $"Проверено: {result.CheckedAt:HH:mm:ss}\n" +

            description +

            serviceWarning +

            "\nИсточник: эффективная GP-политика." +

            "\nTEENGUARD не изменял системные правила.";

        bool warning =
            !result.IsIdentityRunning ||

            result.Policy.State ==
                AppLockerPolicyState.Unknown;

        AppLockerStatusText.Foreground =
            (Brush)FindResource(
                warning

                    ? "BlushedBrick"

                    : "MutedBrush");
    }
}