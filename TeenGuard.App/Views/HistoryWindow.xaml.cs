using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TeenGuard.App.ViewModels;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App.Views;

public sealed record HistoryDisplayRow(
    string Title,
    string Subtitle,
    string Primary,
    string Secondary);

public partial class HistoryWindow : Window
{
    private readonly ApplicationStore? _store;

    private readonly Func<Task<(
        string Summary,
        HistoryDisplayRow[] Rows)>>? _remoteLoader;

    private readonly bool _showStatistics;

    private readonly SemaphoreSlim _storageGate;

    private bool _busy;

    private bool _closed;

    public HistoryWindow(
        ApplicationStore? store,
        bool showStatistics,
        SemaphoreSlim storageGate,
        Func<Task<(
            string Summary,
            HistoryDisplayRow[] Rows)>>? remoteLoader = null)
    {
        InitializeComponent();

        _store = store;

        _remoteLoader = remoteLoader;

        if (store is null && remoteLoader is null)
        {
            throw new ArgumentException(
                "Источник данных не задан.");
        }

        _showStatistics = showStatistics;

        _storageGate = storageGate;

        Title = showStatistics
            ? "TEENGUARD — Статистика"
            : "TEENGUARD — Журнал событий";

        Heading.Text = showStatistics
            ? "Статистика использования"
            : "Журнал событий";

        Description.Text = showStatistics

            ? "Использование приложений сегодня " +
              "и за последние 7 календарных дней."

            : "Изменения правил, решения движка " +
              "и предупреждения об окончании времени.";

        Loaded += async (_, _) =>
            await RefreshDataAsync();

        Closed += (_, _) =>
            _closed = true;
    }

    private async void Refresh_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshDataAsync();
    }

    private async Task RefreshDataAsync()
    {
        if (_busy || _closed)
            return;

        _busy = true;

        SummaryText.Text =
            "Загрузка данных...";

        await _storageGate.WaitAsync();

        try
        {
            var result = _remoteLoader is not null

                ? await _remoteLoader()

                : await Task.Run(() =>
                    _showStatistics
                        ? LoadStatistics()
                        : LoadJournal());

            if (_closed)
                return;

            SummaryText.Text = result.Summary;

            HistoryItems.ItemsSource = result.Rows;
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                SummaryText.Text =
                    $"Ошибка загрузки: {ex.Message}";
            }
        }
        finally
        {
            _storageGate.Release();

            _busy = false;
        }
    }

    private (
        string Summary,
        HistoryDisplayRow[] Rows)
        LoadStatistics()
    {
        DateOnly today =
            DateOnly.FromDateTime(DateTime.Now);

        var statistics =
            _store!.ReadStatistics(today);

        long totalToday =
            statistics.Sum(x => x.TodayTicks);

        long totalWeek =
            statistics.Sum(x => x.WeekTicks);

        string summary =
            $"Сегодня: {FormatTicks(totalToday)}" +
            $"     |     За 7 дней: {FormatTicks(totalWeek)}";

        HistoryDisplayRow[] rows =
            statistics.Select(x =>
                new HistoryDisplayRow(
                    x.Name,
                    x.FilePath,
                    $"Сегодня: {FormatTicks(x.TodayTicks)}",
                    $"За 7 дней: {FormatTicks(x.WeekTicks)}"))
                .ToArray();

        return (summary, rows);
    }

    private (
        string Summary,
        HistoryDisplayRow[] Rows)
        LoadJournal()
    {
        var events = _store!.ReadEvents();

        string summary =
            $"Последние события: {events.Count}";

        HistoryDisplayRow[] rows =
            events.Select(x =>
                new HistoryDisplayRow(
                    TranslateKind(x.Kind),
                    FormatTimestamp(x.Timestamp),
                    x.Name,
                    x.Details))
                .ToArray();

        return (summary, rows);
    }

    internal static string FormatTicks(long ticks)
    {
        return AppRowViewModel.FormatDuration(
            TimeSpan.FromTicks(ticks));
    }

    internal static string FormatTimestamp(
        string timestamp)
    {
        if (DateTimeOffset.TryParse(
                timestamp,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out DateTimeOffset value))
        {
            return value.ToLocalTime()
                .ToString("dd.MM.yyyy HH:mm:ss");
        }

        return timestamp;
    }

    internal static string TranslateKind(string kind)
    {
        return kind switch
        {
            "APP_ADDED" =>
                "Приложение добавлено",

            "APP_REMOVED" =>
                "Приложение удалено из панели",

            "APP_RESTORED" =>
                "Приложение добавлено повторно",

            "RULE_UPDATED" =>
                "Настройки изменены",

            "DECISION_CHANGED" =>
                "Изменение решения движка",

            "TIME_WARNING" =>
                "Предупреждение о времени",

            _ => kind
        };
    }
}