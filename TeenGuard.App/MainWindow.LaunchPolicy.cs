using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using TeenGuard.App.Services;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _launchPolicyRunning;

    private async void LaunchPolicy_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_canEdit ||
            _closing ||
            _closed ||
            _launchPolicyRunning ||
            _dayChanging)
        {
            return;
        }

        string? token = _sessionToken;

        var dialog = new OpenFileDialog
        {
            Title = "Выберите контролируемое приложение",
            Filter = "Исполняемые файлы (*.exe)|*.exe",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        if (!_canEdit ||
            _sessionToken != token ||
            _closing)
        {
            return;
        }

        var application =
            _viewModel.Applications.FirstOrDefault(
                app => string.Equals(
                    app.FilePath,
                    dialog.FileName,
                    StringComparison.OrdinalIgnoreCase));

        if (application is null)
        {
            LaunchPolicyStatusText.Text =
                "Сначала добавьте приложение в TEENGUARD.";

            return;
        }

        string filePath = application.FilePath;

        string applicationName = application.Name;

        bool desiredRestriction = application.IsBlocked;

        string windowsUser = LaunchTestUserText.Text;

        _launchPolicyRunning = true;

        LaunchPolicyButton.IsEnabled = false;

        LaunchTestUserText.IsEnabled = false;

        LaunchPolicyStatusText.Text =
            "Проверка запуска приложения...";

        LaunchPolicyStatusText.Foreground =
            (Brush)FindResource("MutedBrush");

        try
        {
            LaunchPolicyResult result =
                await Task.Run(() =>
                    LaunchPolicyDiagnostics.ReadAsync(
                        filePath,
                        windowsUser));

            if (_closed ||
                _closing ||
                !_canEdit ||
                _sessionToken != token)
            {
                return;
            }

            bool identityRunning =
                string.Equals(
                    result.ServiceStatus,
                    "Running",
                    StringComparison.OrdinalIgnoreCase);

            LaunchPolicyAssessment assessment =
                LaunchPolicyAssessment.Evaluate(
                    result.Policy.State,
                    identityRunning,
                    result.WindowsDecision,
                    desiredRestriction);

            string match =
                assessment.MatchesDesiredPolicy switch
                {
                    true => "Решения совпадают.",
                    false => "Решения не совпадают.",
                    null => "Совпадение не подтверждено."
                };

            LaunchPolicyStatusText.Text =
                $"{applicationName}\n" +

                $"Пользователь Windows: " +
                $"{result.WindowsUser}\n" +

                $"TEENGUARD (снимок): " +
                $"{(desiredRestriction ? "DENY" : "ALLOW")}\n" +

                $"AppLocker: {result.WindowsDecision}\n" +

                $"Режим: {result.Policy.RawMode}\n" +

                $"Состояние: {assessment.State}\n" +

                match + "\n" +

                $"Проверено: {DateTime.Now:HH:mm:ss}\n" +

                "Системные политики не изменены.";

            LaunchPolicyStatusText.Foreground =
                (Brush)FindResource(
                    assessment.MatchesDesiredPolicy == true
                        ? "MutedBrush"
                        : "BlushedBrick");
        }
        catch (Exception ex)
        {
            if (!_closed &&
                !_closing &&
                _canEdit &&
                _sessionToken == token)
            {
                LaunchPolicyStatusText.Text =
                    $"Ошибка проверки: {ex.Message}";

                LaunchPolicyStatusText.Foreground =
                    (Brush)FindResource("BlushedBrick");
            }
        }
        finally
        {
            _launchPolicyRunning = false;

            if (!_closed && !_closing)
            {
                LaunchPolicyButton.IsEnabled =
                    _canEdit;

                LaunchTestUserText.IsEnabled =
                    _canEdit;
            }
        }
    }
}