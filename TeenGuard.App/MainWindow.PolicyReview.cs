using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _policyReviewRunning;

    private CancellationTokenSource?
        _policyReviewCancellation;

    private void RefreshPolicyReviewControls()
    {
        if (!_canEdit)
        {
            _policyReviewCancellation?.Cancel();
        }

        PolicyReviewButton.IsEnabled =
            ServiceClient.IsInstalledAdminLab &&
            _canEdit &&
            !_closing &&
            !_closed &&
            !_policyReviewRunning;
    }

    private async void PolicyReview_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!ServiceClient.IsInstalledAdminLab ||
            !_canEdit ||
            _closing ||
            _closed ||
            _dayChanging ||
            _policyReviewRunning)
        {
            return;
        }

        string? token = _sessionToken;

        string windowsUser =
            LaunchTestUserText.Text.Trim();

        if (string.IsNullOrWhiteSpace(windowsUser))
        {
            PolicyReviewStatusText.Text =
                "Укажите тестовую учётную запись Windows.";

            return;
        }

        _policyReviewRunning = true;

        using var cancellation =
            new CancellationTokenSource();

        _policyReviewCancellation = cancellation;

        RefreshPolicyReviewControls();

        try
        {
            DateTime now = DateTime.Now;

            bool emergency =
                _shutdownMode.IsEmergency;

            var snapshot = _viewModel.Applications
                .Select(app => app.CaptureState())
                .ToArray();

            EnforcementPreview preview =
                await Task.Run(
                    () => EnforcementPlanner.Build(
                        snapshot,
                        now),
                    cancellation.Token);

            if (_closed ||
                _closing ||
                !_canEdit ||
                _sessionToken != token ||
                cancellation.IsCancellationRequested)
            {
                return;
            }

            if (!preview.IsReady)
            {
                PolicyReviewStatusText.Text =
                    preview.Error ??
                    "Не удалось сформировать план.";

                return;
            }

            if (preview.Items.Length == 0)
            {
                PolicyReviewStatusText.Text =
                    "Каталог приложений пуст.";

                return;
            }

            var output = new StringBuilder();

            output.AppendLine(
                $"Пользователь: {windowsUser}");

            output.AppendLine(
                $"Снимок правил: {now:HH:mm:ss}");

            output.AppendLine(
                $"Аварийный режим: " +
                $"{(emergency ? "ON" : "OFF")}");

            output.AppendLine();

            int processed = 0;

            foreach (var item in preview.Items)
            {
                cancellation.Token
                    .ThrowIfCancellationRequested();

                if (_closed ||
                    _closing ||
                    !_canEdit ||
                    _sessionToken != token ||
                    _shutdownMode.IsEmergency != emergency)
                {
                    return;
                }

                PolicyReviewStatusText.Text =
                    $"Проверка {processed + 1}/" +
                    $"{preview.Items.Length}: " +
                    item.Name;

                bool desired =
                    PolicyReconciliation.RequiresRestriction(
                        item.Intent,
                        emergency);

                PolicyReviewAction action;

                try
                {
                    LaunchPolicyResult result =
                        await Task.Run(() =>
                            LaunchPolicyDiagnostics.ReadAsync(
                                item.FilePath,
                                windowsUser,
                                cancellation.Token));

                    bool identityRunning =
                        string.Equals(
                            result.ServiceStatus,
                            "Running",
                            StringComparison.OrdinalIgnoreCase);

                    var assessment =
                        LaunchPolicyAssessment.Evaluate(
                            result.Policy.State,
                            identityRunning,
                            result.WindowsDecision,
                            desired);

                    action =
                        PolicyReconciliation.Evaluate(
                            assessment.State,
                            desired);
                }
                catch (OperationCanceledException)
                    when (cancellation.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    action =
                        PolicyReviewAction.CannotDetermine;
                }

                output.AppendLine(item.Name);

                output.AppendLine(
                    $"  Требуется: " +
                    $"{(desired ? "DENY" : "ALLOW")}");

                output.AppendLine(
                    $"  Результат: {TranslatePolicyAction(action)}");

                output.AppendLine();

                processed++;
            }

            if (_closed ||
                _closing ||
                !_canEdit ||
                _sessionToken != token ||
                cancellation.IsCancellationRequested ||
                _shutdownMode.IsEmergency != emergency)
            {
                return;
            }

            output.AppendLine(
                "Проверка завершена.");

            output.AppendLine(
                "Системные политики не изменены.");

            PolicyReviewStatusText.Text =
                output.ToString();
        }
        catch (OperationCanceledException)
            when (cancellation.IsCancellationRequested)
        {

            if (!_closed &&
                !_closing &&
                _canEdit &&
                _sessionToken == token)
            {
                PolicyReviewStatusText.Text =
                    "Проверка отменена.";
            }
        }
        catch (Exception ex)
        {
            if (!_closed &&
                !_closing &&
                _canEdit &&
                _sessionToken == token)
            {
                PolicyReviewStatusText.Text =
                    $"Ошибка проверки: {ex.Message}";
            }
        }
        finally
        {
            _policyReviewCancellation = null;

            _policyReviewRunning = false;

            if (!_closed && !_closing)
            {
                RefreshPolicyReviewControls();
            }
        }
    }

    private static string TranslatePolicyAction(
        PolicyReviewAction action)
    {
        return action switch
        {
            PolicyReviewAction.NoConflict =>
                "Противоречий не обнаружено.",

            PolicyReviewAction.ReviewMissingRestriction =>
                "Требуется проверить отсутствующий запрет.",

            PolicyReviewAction.AuditMatch =>
                "Запрет соответствует плану в режиме аудита.",

            PolicyReviewAction.ConfiguredRestriction =>
                "Обнаружена соответствующая запрещающая политика.",

            PolicyReviewAction.ReviewExistingRestriction =>
                "Требуется проверить существующий запрет.",

            _ =>
                "Недостаточно данных для принятия решения."
        };
    }
}