using System.Windows;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _productionPaused;

    private bool _productionStateKnown;

    private void ApplyProductionEmergencyState(
        ProductionState state)
    {
        _productionStateKnown = true;

        _productionPaused =
            state.RestrictionsPaused;

        EmergencyModeStatusText.Text =
            _productionPaused

                ? "Аварийный режим активен. " +
                  "Учёт времени продолжается."

                : "Автоматическое штатное закрытие " +
                  "разрешено.";

        ProtectionSummaryText.Text =
            _productionPaused

        ? "Приостановлена"

        : state.TrackingConnected

            ? "Частично активна"

            : "Нет связи с клиентом";

        ProtectionDetailsText.Text =
            "Штатное закрытие приложений. " +
            "Системный запрет запуска не подключён.";

        RefreshShutdownControls();
    }

    private async Task ToggleProductionEmergencyAsync()
    {
        if (!_canEdit ||
            !_productionStateKnown ||
            _closing ||
            _closed ||
            _emergencyBusy ||
            string.IsNullOrEmpty(_sessionToken))
        {
            return;
        }

        string token = _sessionToken;

        _emergencyBusy = true;

        RefreshShutdownControls();

        try
        {
            ServiceResponse response =
                await _serviceClient.SendProductionAsync(
                    ServiceCommands.SetRestrictionsPaused,
                    token: token,
                    restrictionsPaused: !_productionPaused);

            if (_closed ||
                _closing ||
                _sessionToken != token)
            {
                return;
            }

            if (!response.Success ||
                response.State is not ProductionState state)
            {
                throw new InvalidOperationException(
                    response.Message);
            }

            ApplyProductionEmergencyState(state);
        }
        catch (Exception ex)
        {
            if (!_closed && !_closing)
            {
                _productionStateKnown = false;

                EmergencyModeStatusText.Text =
                    "Не удалось подтвердить состояние: " +
                    ex.Message;
            }
        }
        finally
        {
            _emergencyBusy = false;

            if (!_closed && !_closing)
            {
                RefreshShutdownControls();
            }
        }
    }
}