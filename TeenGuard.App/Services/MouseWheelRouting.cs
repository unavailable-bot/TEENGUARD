using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TeenGuard.App.Services;

public static class MouseWheelRouting
{
    public static void Register()
    {
        EventManager.RegisterClassHandler(
            typeof(PasswordBox),
            Mouse.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(OnMouseWheel),
            true);

        EventManager.RegisterClassHandler(
            typeof(TextBox),
            Mouse.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(OnMouseWheel),
            true);
    }

    private static void OnMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
        if (sender is not DependencyObject element)
            return;

        if (sender is TextBox textBox &&
            textBox.AcceptsReturn)
        {
            return;
        }

        DependencyObject? parent =
            VisualTreeHelper.GetParent(element);

        while (parent is not null)
        {
            if (parent is ScrollViewer scrollViewer)
            {
                e.Handled = true;

                var forwardedEvent =
                    new MouseWheelEventArgs(
                        e.MouseDevice,
                        e.Timestamp,
                        e.Delta)
                    {
                        RoutedEvent = Mouse.MouseWheelEvent,
                        Source = scrollViewer
                    };

                scrollViewer.RaiseEvent(
                    forwardedEvent);

                return;
            }

            parent =
                VisualTreeHelper.GetParent(parent);
        }
    }
}