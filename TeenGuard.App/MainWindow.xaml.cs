using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TeenGuard.App.Services;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    private readonly ServiceClient _serviceClient =
        new();

    private readonly DispatcherTimer _statusTimer =
        new()
        {
            Interval = TimeSpan.FromSeconds(3)
        };

    private bool _refreshing;

    private bool _setupOpen;

    private bool _setupOffered;

    private bool _closed;

    private bool _profilesOpen;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();

        DataContext = _viewModel;

        _statusTimer.Tick +=
            async (_, _) =>
                await RefreshServiceAsync();

        Loaded += MainWindow_Loaded;

        Closed += MainWindow_Closed;
    }

    // ==================== LIFECYCLE ====================

    private async void MainWindow_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        _statusTimer.Start();

        await RefreshServiceAsync();
    }

    private void MainWindow_Closed(
        object? sender,
        EventArgs e)
    {
        _closed = true;

        _statusTimer.Stop();
    }

    // ==================== SERVICE CONNECTION ====================

    private async Task RefreshServiceAsync(
        bool offerSetup = true)
    {
        if (_refreshing ||
            _setupOpen ||
            _profilesOpen ||
            _closed)
        {
            return;
        }

        _refreshing = true;

        bool shouldOpenSetup = false;

        try
        {
            ServiceResponse response =
                await _serviceClient.GetStatusAsync();

            if (_closed)
                return;

            if (!response.Success)
            {
                ShowConnectionError(response.Message);

                return;
            }

            ShowOnline(response.DraftSaved);

            if (!response.DraftSaved &&
                offerSetup &&
                !_setupOffered)
            {
                _setupOffered = true;

                shouldOpenSetup = true;
            }
        }
        catch (Exception)
        {
            if (!_closed)
                ShowOffline();
        }
        finally
        {
            _refreshing = false;
        }

        if (shouldOpenSetup && !_closed)
        {
            ShowSetupWindow();

            await RefreshServiceAsync(
                offerSetup: false);
        }
    }

    private void ShowOnline(bool draftSaved)
    {
        ConnectionTitle.Text =
            "TeenGuard.Service подключён";

        ConnectionDetails.Text =
            "Локальный IPC работает. " +
            "Системные ограничения не применяются.";

        ConnectionBadge.Text = "ONLINE";

        ConnectionDot.Fill =
            new SolidColorBrush(
                Color.FromRgb(77, 150, 91));

        ServiceSummaryText.Text = "Online";

        ServiceSummaryText.Foreground =
            ConnectionDot.Fill;

        SetupStateText.Text = draftSaved
            ? "Черновик сохранён"
            : "Настройка не завершена";

        SetupButton.IsEnabled = !draftSaved;

        SetupButton.Content = draftSaved
            ? "Черновик настройки сохранён"
            : "Первоначальная настройка";
    }

    private void ShowOffline()
    {
        ConnectionTitle.Text =
            "TeenGuard.Service недоступен";

        ConnectionDetails.Text =
            "Ожидание подключения к фоновому процессу.";

        ConnectionBadge.Text = "OFFLINE";

        ConnectionDot.Fill =
            (Brush)FindResource("BlushedBrick");

        ServiceSummaryText.Text = "Offline";

        ServiceSummaryText.Foreground =
            ConnectionDot.Fill;

        SetupStateText.Text =
            "Состояние неизвестно";

        SetupButton.IsEnabled = false;

        SetupButton.Content =
            "Первоначальная настройка";
    }

    private void ShowConnectionError(string message)
    {
        ConnectionTitle.Text =
            "Ошибка состояния Worker";

        ConnectionDetails.Text = message;

        ConnectionBadge.Text = "ERROR";

        ConnectionDot.Fill =
            (Brush)FindResource("BlushedBrick");

        ServiceSummaryText.Text = "Error";

        ServiceSummaryText.Foreground =
            ConnectionDot.Fill;

        SetupStateText.Text =
            "Состояние неизвестно";

        SetupButton.IsEnabled = false;
    }

    // ==================== INITIAL SETUP ====================

    private async void OpenInitialSetup_Click(
        object sender,
        RoutedEventArgs e)
    {
        ShowSetupWindow();

        await RefreshServiceAsync(
            offerSetup: false);
    }

    private void ShowSetupWindow()
    {
        if (_setupOpen || _closed)
            return;

        _setupOpen = true;

        _setupOffered = true;

        try
        {
            var window =
                new InitialSetupWindow(
                    _serviceClient)
                {
                    Owner = this
                };

            window.ShowDialog();
        }
        finally
        {
            _setupOpen = false;
        }
    }

    private async void OpenProfiles_Click(
    object sender,
    RoutedEventArgs e)
    {
        if (_profilesOpen ||
            _setupOpen ||
            _closed)
        {
            return;
        }

        _profilesOpen = true;

        try
        {
            var window = new ProfilesWindow(
                _serviceClient)
            {
                Owner = this
            };

            window.ShowDialog();
        }
        finally
        {
            _profilesOpen = false;
        }

        await RefreshServiceAsync(
            offerSetup: false);
    }

    // ==================== ADD APPLICATION ====================

    private void AddApplication_Click(
        object sender,
        RoutedEventArgs e)
    {
        var window = new ApplicationCatalogWindow
        {
            Owner = this
        };

        if (window.ShowDialog() != true)
            return;

        if (window.SelectedApplication is null)
            return;

        bool added = _viewModel.TryAddApplication(
            window.SelectedApplication);

        if (!added)
        {
            MessageBox.Show(
                this,
                "Это приложение уже добавлено в список.",
                "TEENGUARD",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    // ==================== REMOVE APPLICATION ====================

    private void RemoveApplication_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        if (button.DataContext
            is not AppRowViewModel application)
        {
            return;
        }

        MessageBoxResult result = MessageBox.Show(
            this,
            $"Удалить «{application.Name}» из списка TEENGUARD?",
            "Удаление приложения",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (result != MessageBoxResult.Yes)
            return;

        _viewModel.RemoveApplication(application);
    }
}