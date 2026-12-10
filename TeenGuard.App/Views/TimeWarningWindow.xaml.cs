using System;
using System.Windows;
using System.Windows.Threading;

namespace TeenGuard.App.Views;

public partial class TimeWarningWindow : Window
{
    private readonly DispatcherTimer _closeTimer =
        new()
        {
            Interval = TimeSpan.FromSeconds(8)
        };

    public TimeWarningWindow(
        string applicationName,
        TimeSpan remaining)
    {
        InitializeComponent();

        ApplicationNameText.Text =
            applicationName;

        int minutes = Math.Max(
            1,
            (int)Math.Ceiling(
                remaining.TotalMinutes));

        RemainingTimeText.Text =
            remaining <= TimeSpan.Zero

                ? "Время закончилось"
                : $"Осталось: {minutes} мин.";

        WarningMessageText.Text =
            remaining <= TimeSpan.Zero

                ? "Разрешённое время использования " +
                  "приложения исчерпано."

                : minutes <= 1

                    ? "Сохрани прогресс и заверши игру."

                    : minutes <= 5

                        ? "Лучше не начинать новую игру."

                        : "Постарайся закончить " +
                          "текущую игровую сессию.";

        Loaded += Window_Loaded;

        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();

            Close();
        };

        Closed += (_, _) =>
            _closeTimer.Stop();
    }

    private void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        Rect workArea =
            SystemParameters.WorkArea;

        Left = workArea.Right
               - ActualWidth
               - 18;

        Top = workArea.Bottom
              - ActualHeight
              - 18;

        _closeTimer.Start();
    }
}