using System.IO;
using System.Windows;
using System.Windows.Controls;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private string? _remoteCatalogToken;

    private bool _remoteCatalogBusy;

    private bool IsRemoteCatalog =>
        ServiceClient.IsInstalled;

    // ==================== LOAD ====================

    private async Task LoadServiceCatalogAsync(
        string token)
    {
        if (_remoteCatalogBusy)
            return;

        _remoteCatalogBusy = true;

        try
        {
            await ReadServiceCatalogAsync(token);
        }
        catch (Exception ex)
        {
            if (_sessionToken == token && !_closing)
            {
                InvalidateServiceCatalog();

                StorageStatusText.Text =
                    $"Ошибка каталога: {ex.Message}";
            }
        }
        finally
        {
            _remoteCatalogBusy = false;
        }
    }

    private async Task ReadServiceCatalogAsync(
        string token)
    {
        var states = new List<StoredApplication>();

        var paths = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        int? expectedTotal = null;

        for (int offset = 0; ; offset++)
        {
            EnsureCatalogSession(token);

            ServiceResponse response =
                await _serviceClient.ReadRulesAsync(
                    token,
                    offset);

            EnsureCatalogSession(token);

            if (!response.Success ||
                response.Rules is not RulePage page)
            {
                throw new InvalidOperationException(
                    response.Message);
            }

            if (page.Offset != offset ||
                page.Total < 0 ||
                page.Total > 1000)
            {
                throw new InvalidDataException(
                    "Некорректный ответ каталога.");
            }

            expectedTotal ??= page.Total;

            if (expectedTotal != page.Total)
            {
                throw new InvalidDataException(
                    "Каталог изменился во время загрузки.");
            }

            if (offset == page.Total)
                break;

            if (page.Application is null ||
                !paths.Add(page.Application.FilePath))
            {
                throw new InvalidDataException(
                    "Некорректная запись каталога.");
            }

            states.Add(page.Application);

            if (states.Count == page.Total)
                break;
        }

        var rows = await Task.Run(() =>
            states.Select(state => (
                State: state,
                Icon: ApplicationIconService.GetIcon(
                    state.FilePath)))
            .ToArray());

        EnsureCatalogSession(token);

        ClearServiceCatalogRows();

        foreach (var item in rows)
        {
            var row = AppRowViewModel.Restore(
                item.State,
                item.Icon);

            _viewModel.Applications.Add(row);

            row.RuleChanged += ServiceRuleChanged;
        }

        _remoteCatalogToken = token;

        StorageStatusText.Text =
            $"Хранилище службы: {rows.Length} приложений";

        StorageStatusText.Foreground =
            (System.Windows.Media.Brush)
                FindResource("MutedBrush");
    }

    private void EnsureCatalogSession(string token)
    {
        if (_closing ||
            _closed ||
            _sessionToken != token)
        {
            throw new OperationCanceledException(
                "Родительская сессия завершена.");
        }
    }

    private void ClearServiceCatalogRows()
    {
        _catalogGeneration++;

        foreach (var row in _viewModel.Applications)
        {
            row.RuleChanged -= ServiceRuleChanged;
        }

        _viewModel.Applications.Clear();
    }

    private void InvalidateServiceCatalog()
    {
        _remoteViewReady = false;

        _remoteCatalogToken = null;

        ClearServiceCatalogRows();
    }

    // ==================== RULE MAPPING ====================

    private static ManagedApplicationRule ToManagedRule(
        AppRowViewModel row)
    {
        StoredApplication state = row.CaptureState();

        return new ManagedApplicationRule(
            state.FilePath,
            state.Name,
            state.Publisher,
            state.LimitMinutes,
            state.ControlEnabled,
            state.ManualBlocked,
            state.BlockStart,
            state.BlockEnd);
    }

    // ==================== MUTATIONS ====================

    private async Task RunServiceMutationAsync(
        Func<string, Task<ServiceResponse>> operation)
    {
        if (!_canEdit ||
            _remoteCatalogBusy ||
            _closing ||
            _closed ||
            string.IsNullOrEmpty(_sessionToken))
        {
            return;
        }

        string token = _sessionToken;

        _remoteCatalogBusy = true;

        _catalogGeneration++;

        ApplyActiveProfile(_activeProfile);

        try
        {
            ServiceResponse response =
                await operation(token);

            EnsureCatalogSession(token);

            if (!response.Success)
            {
                throw new InvalidOperationException(
                    response.Message);
            }

            await ReadServiceCatalogAsync(token);
        }
        catch (Exception ex)
        {
            if (_sessionToken == token &&
                !_closed &&
                !_closing)
            {
                InvalidateServiceCatalog();

                MessageBox.Show(
                    this,
                    "Не удалось подтвердить изменение.\n" +
                    ex.Message,
                    "TEENGUARD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                StorageStatusText.Text =
                    "Требуется повторная загрузка каталога.";
            }
        }
        finally
        {
            _remoteCatalogBusy = false;

            if (!_closing && !_closed)
            {
                ApplyActiveProfile(_activeProfile);
            }
        }
    }

    // ==================== RULE CHANGES ====================

    private async void ServiceRuleChanged(
        object? sender,
        EventArgs e)
    {
        if (sender is not AppRowViewModel row)
            return;

        ManagedApplicationRule rule =
            ToManagedRule(row);

        await RunServiceMutationAsync(
            token => _serviceClient.SaveRuleAsync(
                token,
                rule));
    }

    // ==================== ADD ====================

    private async Task AddServiceApplicationAsync()
    {
        if (!_canEdit ||
            _catalogBusy ||
            _remoteCatalogBusy ||
            _closing)
        {
            return;
        }

        _catalogBusy = true;

        try
        {
            var window = new ApplicationCatalogWindow
            {
                Owner = this
            };

            if (window.ShowDialog() != true ||
                window.SelectedApplication is null ||
                !_canEdit ||
                _closing)
            {
                return;
            }

            var selected = window.SelectedApplication;

            if (_viewModel.Applications.Any(
                x => string.Equals(
                    x.FilePath,
                    selected.FilePath,
                    StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(
                    this,
                    "Приложение уже добавлено.",
                    "TEENGUARD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            var rule = new ManagedApplicationRule(
                selected.FilePath,
                selected.Name,
                selected.Publisher,
                LimitMinutes: 60,
                ControlEnabled: true,
                ManualBlocked: false,
                BlockStart: null,
                BlockEnd: null);

            await RunServiceMutationAsync(
                token => _serviceClient.SaveRuleAsync(
                    token,
                    rule));
        }
        finally
        {
            _catalogBusy = false;
        }
    }

    // ==================== REMOVE ====================

    private async Task RemoveServiceApplicationAsync(
        object sender)
    {
        if (!_canEdit ||
            _catalogBusy ||
            _remoteCatalogBusy ||
            _closing)
        {
            return;
        }

        if (sender is not Button button ||
            button.DataContext is not AppRowViewModel row)
        {
            return;
        }

        MessageBoxResult confirmed =
            MessageBox.Show(
                this,
                $"Удалить «{row.Name}» из списка?",
                "TEENGUARD",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);

        if (confirmed != MessageBoxResult.Yes)
            return;

        await RunServiceMutationAsync(
            token => _serviceClient.RemoveRuleAsync(
                token,
                row.FilePath));
    }
}