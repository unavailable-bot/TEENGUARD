using System;
using System.Windows.Input;
using TeenGuard.Core.Models;

namespace TeenGuard.App.ViewModels;

public sealed class AppRowViewModel : ObservableObject
{
    private int _limitMinutes;
    private bool _manualBlocked;

    public string Name { get; }

    public string Executable { get; }

    public int UsedMinutes { get; }

    public string Initial => Name.Length > 0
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

    public int LimitMinutes
    {
        get => _limitMinutes;
        set
        {
            if (value <= 0)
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

    public bool IsLimitReached =>
        UsedMinutes >= LimitMinutes;

    public bool IsBlocked =>
        ManualBlocked || IsLimitReached;

    public int RemainingMinutes =>
        Math.Max(0, LimitMinutes - UsedMinutes);

    public double UsagePercent =>
        Math.Clamp(
            UsedMinutes * 100.0 / LimitMinutes,
            0,
            100);

    public string UsageText =>
        $"{UsedMinutes} / {LimitMinutes} мин.";

    public string RemainingText =>
        $"Осталось: {RemainingMinutes} мин.";

    public string StatusText =>
        ManualBlocked
            ? "Заблокировано вручную"
            : IsLimitReached
                ? "Лимит исчерпан"
                : "Доступ разрешён";

    public string BlockButtonText =>
        ManualBlocked
            ? "Снять блокировку"
            : "Блокировать";

    public ICommand ToggleBlockCommand { get; }

    public AppRowViewModel(AppUsageSnapshot snapshot)
    {
        Name = snapshot.Name;
        Executable = snapshot.Executable;
        UsedMinutes = Math.Max(0, snapshot.UsedMinutes);

        _limitMinutes = Math.Max(1, snapshot.LimitMinutes);

        ToggleBlockCommand = new RelayCommand(
            () => ManualBlocked = !ManualBlocked);
    }

    private void RefreshState()
    {
        OnPropertyChanged(nameof(IsLimitReached));
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(RemainingMinutes));
        OnPropertyChanged(nameof(UsagePercent));
        OnPropertyChanged(nameof(UsageText));
        OnPropertyChanged(nameof(RemainingText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(BlockButtonText));
    }
}