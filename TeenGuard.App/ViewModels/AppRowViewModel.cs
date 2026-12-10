using System;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using TeenGuard.Core.Models;
using TeenGuard.Core.Rules;

namespace TeenGuard.App.ViewModels;

public sealed class AppRowViewModel : ObservableObject
{
    private int _limitMinutes;

    private bool _manualBlocked;

    private bool _controlEnabled = true;

    private readonly DailyUsageCounter _usage;

    private DailyBlockWindow? _blockWindow;

    private string _scheduleError = string.Empty;

    private int _previousWarningBand = int.MaxValue;

    // ==================== APPLICATION ====================

    public string Name { get; }

    public string Executable { get; }

    public string FilePath { get; }

    public string Publisher { get; }

    public ImageSource? Icon { get; }

    public string Initial =>
        Name.Length > 0
            ? Name[..1].ToUpperInvariant()
            : "?";

    public int[] LimitOptions { get; } =
    [
        1,
        5,
        10,
        15,
        30,
        45,
        60,
        90,
        120,
        150,
        180,
        240,
        360,
        480
    ];

    // ==================== RULE SETTINGS ====================

    public int LimitMinutes
    {
        get => _limitMinutes;

        set
        {
            if (value <= 0 || value > 1440)
                return;

            if (SetProperty(ref _limitMinutes, value))
                RefreshState();
        }
    }

    public bool ManualBlocked
    {
        get => _manualBlocked;

        private set
        {
            if (SetProperty(ref _manualBlocked, value))
                RefreshState();
        }
    }

    public bool ControlEnabled
    {
        get => _controlEnabled;

        private set
        {
            if (SetProperty(ref _controlEnabled, value))
            {
                _previousWarningBand = int.MaxValue;

                RefreshState();
            }
        }
    }

    // ==================== SCHEDULE ====================

    public string ScheduleStartText { get; set; } =
        "22:00";

    public string ScheduleEndText { get; set; } =
        "08:00";

    public string ScheduleError
    {
        get => _scheduleError;

        private set =>
            SetProperty(ref _scheduleError, value);
    }

    public bool ScheduleEnabled =>
        _blockWindow is not null;

    public string ScheduleDescription =>
        _blockWindow is null

            ? "Расписание отключено"

            : $"Запрещено: " +
              $"{_blockWindow.Start:HH:mm} — " +
              $"{_blockWindow.End:HH:mm}";

    private void ApplySchedule()
    {
        bool validStart =
            TimeOnly.TryParseExact(
                ScheduleStartText,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out TimeOnly start);

        bool validEnd =
            TimeOnly.TryParseExact(
                ScheduleEndText,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out TimeOnly end);

        if (!validStart || !validEnd)
        {
            ScheduleError =
                "Введите время в формате ЧЧ:ММ.";

            return;
        }

        if (start == end)
        {
            ScheduleError =
                "Начало и конец не должны совпадать.";

            return;
        }

        _blockWindow =
            new DailyBlockWindow(start, end);

        ScheduleError = string.Empty;

        _previousWarningBand = int.MaxValue;

        RefreshState();
    }

    private void ClearSchedule()
    {
        _blockWindow = null;

        ScheduleError = string.Empty;

        _previousWarningBand = int.MaxValue;

        RefreshState();
    }

    // ==================== USAGE ====================

    public TimeSpan UsedToday =>
        _usage.UsedToday;

    public int UsedMinutes =>
        (int)UsedToday.TotalMinutes;

    public void UpdateUsage(
        DateOnly day,
        TimeSpan elapsed)
    {
        if (_usage.ResetFor(day))
        {
            _previousWarningBand = int.MaxValue;
        }

        if (ControlEnabled)
        {
            _usage.Add(day, elapsed);
        }

        RefreshState();
    }

    // ==================== RULE ENGINE ====================

    public AppRule Rule => new(
        IsEnabled: ControlEnabled,
        IsManuallyBlocked: ManualBlocked,
        DailyLimit:
            TimeSpan.FromMinutes(LimitMinutes),
        BlockWindow: _blockWindow);

    public RuleDecision Decision =>
        RuleEngine.Evaluate(
            Rule,
            UsedToday,
            TimeOnly.FromDateTime(DateTime.Now));

    public bool IsBlocked =>
        Decision.IsBlocked;

    public bool IsLimitReached =>
        UsedToday >=
            TimeSpan.FromMinutes(LimitMinutes);

    public int RemainingMinutes =>
        (int)Math.Ceiling(
            Decision.RemainingTime.TotalMinutes);

    public double UsagePercent =>
        Math.Clamp(
            UsedToday.TotalMinutes
            * 100.0
            / LimitMinutes,
            0,
            100);

    // ==================== WARNINGS ====================

    public TimeSpan? TakeWarning(
        TimeOnly localTime)
    {
        TimeSpan? remaining =
            ScreenTimePolicy
                .GetTimeUntilRestriction(
                    Rule,
                    UsedToday,
                    localTime);

        int currentBand =
            ScreenTimePolicy.GetWarningBand(
                remaining);

        bool shouldWarn =
            currentBand < _previousWarningBand;

        _previousWarningBand = currentBand;

        return shouldWarn
            ? remaining
            : null;
    }

    // ==================== UI STATE ====================

    public string UsageText =>
        $"{FormatDuration(UsedToday)} / " +
        $"{LimitMinutes} мин.";

    public string RemainingText =>
        $"Осталось по дневному лимиту: " +
        $"{FormatDuration(Decision.RemainingTime)}";

    public string StatusText =>
        Decision.Reason switch
        {
            RuleReason.ControlDisabled =>
                "Контроль отключён",

            RuleReason.ManualBlock =>
                "Правило: ручной запрет",

            RuleReason.ScheduleBlock =>
                "Правило: запрет по расписанию",

            RuleReason.DailyLimitReached =>
                "Правило: лимит исчерпан",

            _ => "Правило: разрешить"
        };

    public string DecisionCode =>
        Decision.IsBlocked
            ? "DENY"
            : "ALLOW";

    public string BlockButtonText =>
        ManualBlocked
            ? "Снять блокировку"
            : "Блокировать";

    public string ControlButtonText =>
        ControlEnabled
            ? "Контроль: включён"
            : "Контроль: отключён";

    public static string FormatDuration(
        TimeSpan time)
    {
        long totalSeconds =
            Math.Max(0, (long)time.TotalSeconds);

        long hours = totalSeconds / 3600;

        long minutes =
            totalSeconds % 3600 / 60;

        long seconds =
            totalSeconds % 60;

        return
            $"{hours:00}:{minutes:00}:{seconds:00}";
    }

    // ==================== COMMANDS ====================

    public ICommand ToggleBlockCommand { get; }

    public ICommand ToggleControlCommand { get; }

    public ICommand ApplyScheduleCommand { get; }

    public ICommand ClearScheduleCommand { get; }

    // ==================== CONSTRUCTOR ====================

    public AppRowViewModel(
        AppUsageSnapshot snapshot,
        ImageSource? icon = null)
    {
        Name = snapshot.Name;

        Executable = snapshot.Executable;

        FilePath = snapshot.FilePath;

        Publisher = snapshot.Publisher;

        Icon = icon;

        _usage = new DailyUsageCounter(
            DateOnly.FromDateTime(DateTime.Now),

            TimeSpan.FromMinutes(
                Math.Max(0, snapshot.UsedMinutes)));

        _limitMinutes = Math.Clamp(
            snapshot.LimitMinutes,
            1,
            1440);

        ToggleBlockCommand = new RelayCommand(
            () => ManualBlocked = !ManualBlocked);

        ToggleControlCommand = new RelayCommand(
            () => ControlEnabled = !ControlEnabled);

        ApplyScheduleCommand =
            new RelayCommand(ApplySchedule);

        ClearScheduleCommand =
            new RelayCommand(ClearSchedule);
    }

    // ==================== REFRESH ====================

    private void RefreshState()
    {
        OnPropertyChanged(nameof(UsedToday));
        OnPropertyChanged(nameof(UsedMinutes));
        OnPropertyChanged(nameof(Rule));
        OnPropertyChanged(nameof(Decision));
        OnPropertyChanged(nameof(IsLimitReached));
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(RemainingMinutes));
        OnPropertyChanged(nameof(UsagePercent));
        OnPropertyChanged(nameof(UsageText));
        OnPropertyChanged(nameof(RemainingText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(DecisionCode));
        OnPropertyChanged(nameof(BlockButtonText));
        OnPropertyChanged(nameof(ControlButtonText));
        OnPropertyChanged(nameof(ScheduleEnabled));
        OnPropertyChanged(nameof(ScheduleDescription));
    }
}