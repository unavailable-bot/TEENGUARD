using System;
using System.Windows;

namespace TeenGuard.App.Views;

public partial class RecoveryKeyWindow : Window
{
    public RecoveryKeyWindow(string recoveryKey)
    {
        InitializeComponent();

        RecoveryKeyBox.Text = recoveryKey;

        Closed += (_, _) =>
            RecoveryKeyBox.Clear();
    }

    private void CopyButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(
                RecoveryKeyBox.Text);

            CopyButton.Content =
                "Ключ скопирован!";

            CopyStatusText.Text =
                "Сохраните ключ в безопасном месте. " +
                "Затем очистите буфер обмена.";
        }
        catch (Exception)
        {
            CopyStatusText.Text =
                "Буфер обмена недоступен. " +
                "Выделите ключ и нажмите Ctrl+C.";
        }
    }
}