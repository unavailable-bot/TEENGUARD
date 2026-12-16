using System.Windows;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App.Views;

public partial class SettingsWindow : Window
{
    public string SelectedChildAccount =>
    ChildAccountText.Text.Trim();

    public BackupSettings? SelectedSettings
    {
        get;
        private set;
    }

    public SettingsWindow(
        BackupSettings settings,
        string[] directories,
        string diagnostics,
        bool installed = false,
        string childAccount = "")
    {
        InitializeComponent();

        ChildAccountPanel.Visibility =
            installed

        ? Visibility.Visible

        : Visibility.Collapsed;

        ChildAccountText.Text = childAccount;

        IntervalCombo.ItemsSource =
            BackupSettings.IntervalOptions;

        RetentionCombo.ItemsSource =
            BackupSettings.RetentionOptions;

        IntervalCombo.SelectedItem =
            settings.IntervalMinutes;

        RetentionCombo.SelectedItem =
            settings.CopiesPerDirectory;

        LocationsText.Text =
            string.Join("\n", directories);

        DiagnosticsText.Text = diagnostics;
    }

    private void Save_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (IntervalCombo.SelectedItem is not int interval ||
            RetentionCombo.SelectedItem is not int retention)
        {
            return;
        }

        var settings = new BackupSettings(
            interval,
            retention);

        settings.Validate();

        SelectedSettings = settings;

        DialogResult = true;
    }
}