using System;
using System.Globalization;
using System.Linq;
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
    private readonly ApplicationStore _store;

    private readonly bool _showStatistics;

    public HistoryWindow(
        ApplicationStore store,
        bool showStatistics)
    {
        InitializeComponent();

        _store = store;

        _showStatistics = showStatistics;

        Title = showStatistics
            ? "TEENGUARD — Статистика"
            : "TEENGUARD — Журнал событий";

        Heading.Text = showStatistics
            ? "Статистика использования"
            : "Журнал событий";

        Description.Text = showStatistics

            ? "Использование выбранных приложений " +
              "сегодня и за последние 7 календарных дней."

            : "Изменения правил, решения движка " +
              "и предупреждения об окончании времени.";

        RefreshData();
    }

    private void Refresh_Click(
        object sender,
        RoutedEventArgs e)
    {
        RefreshData();
    }

    private void RefreshData()
    {
        try
        {
            if (_showStatistics)
                LoadStatistics();
            else
                LoadJournal();
        }
        catch (Exception ex)
        {
            SummaryText.Text =
                $"Ошибка загрузки: {ex.Message}";
        }
    }

    private void LoadStatistics()
    {
        DateOnly today =
            DateOnly.FromDateTime(DateTime.Now);

        var statistics =
            _store.ReadStatistics(today);

        long totalToday =
            statistics.Sum(x => x.TodayTicks);

        long totalWeek =
            statistics.Sum(x => x.WeekTicks);

        SummaryText.Text =
            $"Сегодня: {FormatTicks(totalToday)}" +
            $"     |     За 7 дней: {FormatTicks(totalWeek)}";

        HistoryItems.ItemsSource =
            statistics.Select(x =>
                new HistoryDisplayRow(
                    x.Name,
                    x.FilePath,
                    $"Сегодня: {FormatTicks(x.TodayTicks)}",
                    $"За 7 дней: {FormatTicks(x.WeekTicks)}"))
                .ToArray();
    }

    private void LoadJournal()
    {
        var events = _store.ReadEvents();

        SummaryText.Text =
            $"Последние события: {events.Count}";

        HistoryItems.ItemsSource =
            events.Select(x =>
                new HistoryDisplayRow(
                    TranslateKind(x.Kind),
                    FormatTimestamp(x.Timestamp),
                    x.Name,
                    x.Details))
                .ToArray();
    }

    private static string FormatTicks(
        long ticks)
    {
        return AppRowViewModel.FormatDuration(
            TimeSpan.FromTicks(ticks));
    }

    private static string FormatTimestamp(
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

    private static string TranslateKind(
        string kind)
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