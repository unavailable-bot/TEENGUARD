using System;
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

    public string Name { get; }

    public string Executable { get; }

    public string FilePath { get; }

    public string Publisher { get; }

    public ImageSource? Icon { get; }

    public int UsedMinutes { get; }

    public string Initial =>
        Name.Length > 0
            ? Name[..1].ToUpperInvariant()
            : "?";

    public int[] LimitOptions { get; } =
    [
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
                RefreshState();
        }
    }

    // ==================== RULE ENGINE ====================

    public AppRule Rule => new(
        IsEnabled: ControlEnabled,
        IsManuallyBlocked: ManualBlocked,
        DailyLimit: TimeSpan.FromMinutes(LimitMinutes));

    public RuleDecision Decision =>
        RuleEngine.Evaluate(
            Rule,
            TimeSpan.FromMinutes(UsedMinutes),
            TimeOnly.FromDateTime(DateTime.Now));

    public bool IsBlocked =>
        Decision.IsBlocked;

    public bool IsLimitReached =>
        UsedMinutes >= LimitMinutes;

    public int RemainingMinutes =>
        (int)Math.Ceiling(
            Decision.RemainingTime.TotalMinutes);

    public double UsagePercent =>
        Math.Clamp(
            UsedMinutes * 100.0 / LimitMinutes,
            0,
            100);

    // ==================== UI STATE ====================

    public string UsageText =>
        $"{UsedMinutes} / {LimitMinutes} мин.";

    public string RemainingText =>
        $"Осталось: {RemainingMinutes} мин.";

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

    // ==================== COMMANDS ====================

    public ICommand ToggleBlockCommand { get; }

    public ICommand ToggleControlCommand { get; }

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

        UsedMinutes = Math.Max(
            0,
            snapshot.UsedMinutes);

        _limitMinutes = Math.Clamp(
            snapshot.LimitMinutes,
            1,
            1440);

        ToggleBlockCommand = new RelayCommand(
            () => ManualBlocked = !ManualBlocked);

        ToggleControlCommand = new RelayCommand(
            () => ControlEnabled = !ControlEnabled);
    }

    // ==================== REFRESH ====================

    private void RefreshState()
    {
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
    }
}