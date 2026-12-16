using System.IO;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private bool _remoteViewReady;

    private bool _viewRefreshBusy;

    private long _catalogGeneration;

    private async Task RefreshViewCatalogAsync(
        bool usageOnly)
    {
        if (_viewRefreshBusy ||
            _remoteCatalogBusy ||
            _closing ||
            _closed)
        {
            return;
        }

        _viewRefreshBusy = true;

        string? token = _sessionToken;

        long generation = _catalogGeneration;

        try
        {
            var states =
                new List<StoredApplication>();

            var paths = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            int? total = null;

            for (int offset = 0; ; offset++)
            {
                ServiceResponse response =
                    await _serviceClient.SendProductionAsync(
                        ServiceCommands.ReadViewRules,
                        offset: offset);

                if (!IsViewRequestCurrent(
                        token,
                        generation))
                {
                    return;
                }

                if (!response.Success ||
                    response.Rules is not RulePage page)
                {
                    throw new InvalidDataException(
                        response.Message);
                }

                if (page.Offset != offset ||
                    page.Total < 0 ||
                    page.Total > 1000)
                {
                    throw new InvalidDataException(
                        "Некорректный ответ службы.");
                }

                total ??= page.Total;

                if (total != page.Total)
                {
                    throw new InvalidDataException(
                        "Каталог изменился.");
                }

                if (offset == page.Total)
                    break;

                if (page.Application is null ||
                    !paths.Add(page.Application.FilePath))
                {
                    throw new InvalidDataException(
                        "Некорректная запись приложения.");
                }

                states.Add(page.Application);

                if (states.Count == page.Total)
                    break;
            }

            if (!IsViewRequestCurrent(
                    token,
                    generation))
            {
                return;
            }

            if (usageOnly)
            {
                foreach (StoredApplication state in states)
                {
                    AppRowViewModel? row =
                        FindCatalogRow(state.FilePath);

                    row?.RestoreUsage(
                        state.UsageDay,
                        state.UsedTicks);
                }

                return;
            }

            bool structureChanged =
                _viewModel.Applications.Count !=
                    states.Count ||

                states.Any(state =>
                {
                    var row =
                        FindCatalogRow(state.FilePath);

                    if (row is null)
                        return true;

                    StoredApplication current =
                        row.CaptureState();

                    return current with
                    {
                        UsedTicks = state.UsedTicks,
                        UsageDay = state.UsageDay,
                        Reason = state.Reason
                    } != state;
                });

            if (structureChanged)
            {
                var rows = await Task.Run(() =>
                    states.Select(state => (
                        State: state,
                        Icon: ApplicationIconService.GetIcon(
                            state.FilePath)))
                    .ToArray());

                if (!IsViewRequestCurrent(
                        token,
                        generation))
                {
                    return;
                }

                ClearServiceCatalogRows();

                foreach (var item in rows)
                {
                    _viewModel.Applications.Add(
                        AppRowViewModel.Restore(
                            item.State,
                            item.Icon));
                }
            }
            else
            {
                foreach (StoredApplication state in states)
                {
                    FindCatalogRow(state.FilePath)
                        ?.RestoreUsage(
                            state.UsageDay,
                            state.UsedTicks);
                }
            }

            _remoteViewReady = true;

            StorageStatusText.Text =
                $"Хранилище службы: {states.Count} приложений";

            ApplyActiveProfile(null);
        }
        catch (Exception ex)
        {
            if (!_closed &&
                !_closing &&
                _sessionToken == token &&
                _catalogGeneration == generation)
            {
                if (!usageOnly)
                {
                    InvalidateServiceCatalog();

                    ApplyActiveProfile(null);
                }

                StorageStatusText.Text =
                    $"Каталог недоступен: {ex.Message}";
            }
        }
        finally
        {
            _viewRefreshBusy = false;
        }
    }

    private bool IsViewRequestCurrent(
        string? token,
        long generation)
    {
        return !_closed &&
               !_closing &&
               !_remoteCatalogBusy &&
               _sessionToken == token &&
               _catalogGeneration == generation;
    }

    private AppRowViewModel? FindCatalogRow(
        string path)
    {
        return _viewModel.Applications
            .FirstOrDefault(row =>
                string.Equals(
                    row.FilePath,
                    path,
                    StringComparison.OrdinalIgnoreCase));
    }
}