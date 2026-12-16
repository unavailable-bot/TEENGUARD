using System.Windows;
using TeenGuard.App.Views;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _remoteSettingsOpening;

    private async Task OpenRemoteSettingsAsync()
    {
        if (!_canEdit ||
            _closing ||
            _closed ||
            _remoteSettingsOpening ||
            string.IsNullOrEmpty(_sessionToken))
        {
            return;
        }

        string token = _sessionToken;

        _remoteSettingsOpening = true;

        try
        {
            ServiceResponse response =
                await _serviceClient.SendProductionAsync(
                    ServiceCommands.ReadSettings,
                    token: token);

            if (_closing ||
                _closed ||
                !_canEdit ||
                _sessionToken != token)
            {
                return;
            }

            if (!response.Success ||
                response.Settings is not ProductionSettings settings)
            {
                throw new InvalidOperationException(
                    response.Message);
            }

            var window = new SettingsWindow(
                settings.Backup,
                response.BackupDirectories ?? [],
                response.State?.BackupStatus
                    ?? "Состояние неизвестно.",
                installed: true,
                childAccount: settings.ChildAccount)
            {
                Owner = this
            };

            _settingsWindow = window;

            if (window.ShowDialog() != true ||
                window.SelectedSettings is null)
            {
                return;
            }

            if (_closing ||
                _closed ||
                !_canEdit ||
                _sessionToken != token)
            {
                return;
            }

            var requested = new ProductionSettings(
                window.SelectedSettings,
                window.SelectedChildAccount);

            ServiceResponse saved =
                await _serviceClient.SendProductionAsync(
                    ServiceCommands.SaveSettings,
                    token: token,
                    settings: requested);

            if (!saved.Success)
            {
                throw new InvalidOperationException(
                    saved.Message);
            }

            if (!_closing &&
                !_closed &&
                _sessionToken == token)
            {
                BackupStatusText.Text =
                    "Настройки службы сохранены.";
            }
        }
        catch (Exception ex)
        {
            if (!_closed && !_closing)
            {
                MessageBox.Show(
                    this,
                    ex.Message,
                    "TEENGUARD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        finally
        {
            _settingsWindow = null;

            _remoteSettingsOpening = false;
        }
    }
}