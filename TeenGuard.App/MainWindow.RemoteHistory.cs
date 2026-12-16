using System.IO;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class MainWindow
{
    private void OpenRemoteHistory(bool showStatistics)
    {
        if (_closing ||
            _closed ||
            _historyOpening ||
            (!showStatistics && !_canEdit))
        {
            return;
        }

        string? token = _sessionToken;

        _historyOpening = true;

        _historyIsJournal = !showStatistics;

        try
        {
            _historyWindow = new HistoryWindow(
                null,
                showStatistics,
                _storageGate,
                () => ReadRemoteHistoryAsync(
                    showStatistics,
                    token))
            {
                Owner = this
            };

            _historyWindow.ShowDialog();
        }
        finally
        {
            _historyWindow = null;

            _historyIsJournal = false;

            _historyOpening = false;
        }
    }

    private async Task<(
        string Summary,
        HistoryDisplayRow[] Rows)>
        ReadRemoteHistoryAsync(
            bool statistics,
            string? token)
    {
        var stats = new List<UsageStatistics>();

        var events = new List<HistoryEntry>();

        int? expectedTotal = null;

        for (int offset = 0; ; offset++)
        {
            if (_closing ||
                _closed ||
                (!statistics &&
                    (_sessionToken != token || !_canEdit)))
            {
                throw new OperationCanceledException(
                    "Сессия завершена.");
            }

            ServiceResponse response =
                await _serviceClient.SendProductionAsync(
                    statistics

                        ? ServiceCommands.ReadStatistics

                        : ServiceCommands.ReadJournal,

                    token: statistics
                        ? null
                        : token,

                    offset: offset);

            if (!response.Success ||
                response.History is not HistoryPage page)
            {
                throw new InvalidDataException(
                    response.Message);
            }

            if (_closing ||
                _closed ||
                (!statistics &&
                    (_sessionToken != token || !_canEdit)))
            {
                throw new OperationCanceledException(
                    "Сессия завершена.");
            }

            if (page.Offset != offset ||
                page.Total < 0 ||
                page.Total > 1000)
            {
                throw new InvalidDataException(
                    "Некорректный ответ службы.");
            }

            expectedTotal ??= page.Total;

            if (expectedTotal != page.Total)
            {
                throw new InvalidDataException(
                    "История изменилась. Нажмите «Обновить».");
            }

            if (offset == page.Total)
                break;

            if (statistics &&
                page.Statistics is UsageStatistics stat)
            {
                stats.Add(stat);
            }
            else if (!statistics &&
                     page.Event is HistoryEntry entry)
            {
                events.Add(entry);
            }
            else
            {
                throw new InvalidDataException(
                    "Некорректная запись истории.");
            }

            if (offset + 1 == page.Total)
                break;
        }

        if (statistics)
        {
            long today = stats.Sum(x => x.TodayTicks);

            long week = stats.Sum(x => x.WeekTicks);

            string summary =
                $"Сегодня: {HistoryWindow.FormatTicks(today)}" +
                $" | За 7 дней: {HistoryWindow.FormatTicks(week)}";

            HistoryDisplayRow[] rows = stats
                .Select(x => new HistoryDisplayRow(
                    x.Name,
                    x.FilePath,
                    $"Сегодня: {HistoryWindow.FormatTicks(x.TodayTicks)}",
                    $"За 7 дней: {HistoryWindow.FormatTicks(x.WeekTicks)}"))
                .ToArray();

            return (summary, rows);
        }

        return (
            $"Последние события: {events.Count}",
            events.Select(x => new HistoryDisplayRow(
                HistoryWindow.TranslateKind(x.Kind),
                HistoryWindow.FormatTimestamp(x.Timestamp),
                x.Name,
                x.Details))
                .ToArray());
    }
}