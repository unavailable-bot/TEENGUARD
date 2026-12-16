using System;
using System.ComponentModel;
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

    private string? _sessionToken;

    private ProfileInfo? _activeProfile;

    private ProfileInfo? _childProfile;

    private bool _canEdit;

    public MainWindow()
    {
        InitializeComponent();

        var version = typeof(MainWindow)
            .Assembly
            .GetName()
            .Version;

        Title = $"TEENGUARD — Alpha {version?.ToString(3)}";

        _viewModel = new MainViewModel();

        DataContext = _viewModel;

        _statusTimer.Tick +=
            async (_, _) =>
                await RefreshServiceAsync();

        Loaded += MainWindow_Loaded;

        Closed += MainWindow_Closed;

        Closing += MainWindow_Closing;
    }

    // ==================== LIFECYCLE ====================

    private async void MainWindow_Loaded(
    object sender,
    RoutedEventArgs e)
    {
        if (_startupTask is not null)
            return;

        if (IsRemoteCatalog)
        {
            _startupTask = Task.FromResult(true);

            StatisticsNavButton.IsEnabled = false;

            TrackingButton.Visibility =
                Visibility.Collapsed;

            StorageStatusText.Text =
                "Загрузка каталога из службы...";

            EmergencyModeStatusText.Text =
                "Системное аварийное управление " +
                "ещё не подключено.";

            if (ServiceClient.IsInstalledChild)
            {
                ProfilesNavButton.Visibility =
                    Visibility.Collapsed;

                InitializeScreenTime();
            }
            else
            {
                TrackingStatusText.Text =
                    "Ожидание пользовательской сессии.";
            }

            ApplyActiveProfile(null);

            _statusTimer.Start();

            await RefreshServiceAsync();

            return;
        }

        _startupTask =
            InitializeStorageWithRunMarkerAsync();

        bool initialized =
            await _startupTask;

        if (_closing || _closed)
            return;

        if (initialized)
        {
            StatisticsNavButton.IsEnabled = true;

            InitializeScreenTime();

            RefreshShutdownControls();

            CheckpointStorage(force: true);
        }

        _statusTimer.Start();

        await RefreshServiceAsync();
    }

    private async void MainWindow_Closing(
    object? sender,
    CancelEventArgs e)
    {
        if (_allowClose)
            return;

        e.Cancel = true;

        if (_closing)
            return;

        _closing = true;

        _shutdownRequestCancellation?.Cancel();

        CancelProductionClose();

        _policyReviewCancellation?.Cancel();

        IsEnabled = false;

        _usageTimer.Stop();

        _statusTimer.Stop();

        StorageStatusText.Text =
            "Завершение работы. Сохранение данных...";

        // Ensure the original Closing event has returned.

        await System.Windows.Threading.Dispatcher.Yield(
            DispatcherPriority.Background);

        try
        {
            if (_startupTask is not null)
            {
                await _startupTask;
            }

            if (_applicationStore is not null)
            {
                bool saved =
                    await SaveStorageAsync(
                        forceBackup: true);

                if (saved)
                {
                    await CompleteRunMarkerAsync();
                }

                if (!saved)
                {
                    MessageBox.Show(
                        this,
                        "Последние данные не удалось сохранить.",
                        "TEENGUARD",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }
        }
        finally
        {
            _allowClose = true;

            Close();
        }
    }

    private void MainWindow_Closed(
        object? sender,
        EventArgs e)
    {
        _closed = true;

        StopScreenTime();

        _statusTimer.Stop();

        _sessionToken = null;

        _activeProfile = null;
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

            if (IsRemoteCatalog &&
                response.State is ProductionState state)
            {
                if (ServiceClient.IsInstalledAdminLab)
                {
                    TrackingStatusText.Text =
                        state.TrackingConnected

                            ? "Пользовательский учёт времени подключён."

                            : "Пользовательский учёт времени не подключён.";

                    BackupStatusText.Text =
                        state.BackupStatus;
                }

                ApplyProductionEmergencyState(state);
            }

            await RefreshActiveSessionAsync();

            if (_closed || _profilesOpen)
                return;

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
        ServiceModeText.Text =
            IsRemoteCatalog

                ? "Системная служба Windows"

                : "Режим разработки";

        ConnectionTitle.Text =
            ServiceClient.IsInstalledAdminLab

                ? "TeenGuard.AdminLab подключён"

                : "TeenGuard.Service подключён";

        ConnectionDetails.Text =
            ServiceClient.IsInstalledAdminLab

                ? "Установленная служба · административный IPC. " +
                  "Лабораторные данные. " +
                  "Системные ограничения не применяются автоматически."

                : "Локальный IPC работает. " +
                  "Системные ограничения не применяются.";

        ConnectionBadge.Text = "ONLINE";

        ConnectionDot.Fill =
            new SolidColorBrush(
                Color.FromRgb(77, 150, 91));

        ServiceSummaryText.Text = "Online";

        ServiceSummaryText.Foreground =
            ConnectionDot.Fill;

        SetupStateText.Text = draftSaved
            ? "Первичная настройка сохранена"
            : "Требуется первоначальная настройка";

        SetupButton.IsEnabled = !draftSaved;

        SetupButton.Content = "Первоначальная настройка";

        SetupButton.Visibility = draftSaved
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (ServiceClient.IsInstalledChild)
        {
            ConnectionTitle.Text =
                "TEENGUARD подключён";

            ConnectionDetails.Text =
                "Пользовательский режим. " +
                "Доступны лимиты и статистика.";

            SetupButton.Visibility =
                Visibility.Collapsed;

            SetupStateText.Text =
                "Пользовательский профиль";
        }
    }

    private void ShowOffline()
    {
        _productionStateKnown = false;

        ClearSession();

        ConnectionTitle.Text =
            "TeenGuard.Service недоступен";

        ConnectionDetails.Text =
            _screenTimeInitialized

        ? "Worker недоступен. " +
          "Локальный учёт продолжает работать. " +
          "Родительская авторизация недоступна."

        : "Worker недоступен. " +
          "Локальный учёт не инициализирован.";

        ConnectionBadge.Text = "OFFLINE";

        ConnectionDot.Fill =
            (Brush)FindResource("BlushedBrick");

        ServiceSummaryText.Text = "Offline";

        ServiceSummaryText.Foreground =
            ConnectionDot.Fill;

        SetupStateText.Text =
            "Состояние неизвестно";

        SetupButton.IsEnabled = false;

        SetupButton.Visibility = Visibility.Collapsed;

        SetupButton.Content =
            "Первоначальная настройка";

        if (IsRemoteCatalog)
        {
            TrackingStatusText.Text =
                "Учёт через службу недоступен.";

            StorageStatusText.Text =
                "Каталог службы недоступен.";

            StatisticsNavButton.IsEnabled = false;
        }
    }

    private void ShowConnectionError(string message)
    {
        _productionStateKnown = false;

        ClearSession();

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

        SetupButton.Visibility = Visibility.Collapsed;
    }

    private async Task RefreshActiveSessionAsync()
    {
        if (ServiceClient.IsInstalledChild)
        {
            ApplyActiveProfile(null);

            await RefreshViewCatalogAsync(
                usageOnly: false);

            return;
        }

        string? token = _sessionToken;

        ServiceResponse response =
            await _serviceClient.SendProfileAsync(
                string.IsNullOrEmpty(token)
                    ? ProfileCommands.List
                    : ProfileCommands.GetSession,

                string.IsNullOrEmpty(token)
                    ? null
                    : new ProfileRequest(
                        SessionToken: token));

        if (_closed ||
            _profilesOpen ||
            _sessionToken != token)
        {
            return;
        }

        if (response.Profile is not null)
        {
            _childProfile =
                response.Profile.Profiles
                    .FirstOrDefault(p =>
                        p.Role == ProfileRole.Child);
        }

        if (string.IsNullOrEmpty(token) ||
            !response.Success ||
            response.Profile?.VerifiedProfile is null)
        {
            if (IsRemoteCatalog &&
                string.IsNullOrEmpty(token) &&
                response.Success)
            {
                ApplyActiveProfile(null);

                await RefreshViewCatalogAsync(
                    usageOnly: false);

                return;
            }

            ClearSession();

            return;
        }

        if (IsRemoteCatalog &&
            _remoteCatalogToken != token &&
            !_remoteCatalogBusy)
        {
            await LoadServiceCatalogAsync(token);
        }

        if (_closed ||
            _closing ||
            _sessionToken != token)
        {
            return;
        }

        ApplyActiveProfile(
            response.Profile.VerifiedProfile);

        if (IsRemoteCatalog &&
            _remoteCatalogToken == token)
        {
            await RefreshViewCatalogAsync(
                usageOnly: true);
        }
    }

    private void ApplyActiveProfile(
    ProfileInfo? profile)
    {
        profile ??= _childProfile;

        _activeProfile = profile;

        bool isParent =
            profile?.Role is
                ProfileRole.Owner or
                ProfileRole.Parent;

        _canEdit =
            isParent &&
            !_closing &&
            (IsRemoteCatalog

        ? !string.IsNullOrEmpty(_sessionToken) &&
          _remoteCatalogToken == _sessionToken

        : _applicationStore is not null);

        bool diagnosticsRequested =
            Environment.GetCommandLineArgs().Contains(
                "--diagnostics",
                StringComparer.OrdinalIgnoreCase);

        DiagnosticsPanel.Visibility =
            _canEdit && diagnosticsRequested

                ? Visibility.Visible

                : Visibility.Collapsed;

        EmergencyPanel.Visibility =
            _canEdit

                ? Visibility.Visible

                : Visibility.Collapsed;

        ActiveProfileText.Text =
            profile?.Label
            ?? "Child · режим просмотра";

        ApplicationsNavButton.IsEnabled =
            _canEdit && !_remoteCatalogBusy;

        AddApplicationButton.IsEnabled =
            _canEdit && !_remoteCatalogBusy;

        ApplicationCards.IsEnabled =
            _canEdit && !_remoteCatalogBusy;

        JournalNavButton.IsEnabled =
            _canEdit && !_closing;

        SettingsNavButton.IsEnabled =
            _canEdit && !_closing;

        if (IsRemoteCatalog)
        {
            StatisticsNavButton.IsEnabled =
                !_closing &&
                (_remoteViewReady ||
                 (_sessionToken is not null &&
                  _remoteCatalogToken == _sessionToken));
        }

        EnforcementPreviewButton.IsEnabled =
            _canEdit &&
            !_closing &&
            !_enforcementPreviewRunning;

        AppLockerDiagnosticButton.IsEnabled =
            _canEdit &&
            !_closing &&
            !_appLockerDiagnosticRunning;

        RefreshShutdownControls();

        LaunchPolicyButton.IsEnabled =
            _canEdit &&
            !_closing &&
            !_launchPolicyRunning;

        LaunchTestUserText.IsEnabled =
            _canEdit &&
            !_closing &&
            !_launchPolicyRunning;

        RefreshPolicyReviewControls();

        if (!_canEdit)
        {
            PolicyReviewStatusText.Text =
                "Системная диагностика доступна родителям.";
        }

        if (!_canEdit)
        {
            LaunchTestUserText.Clear();

            LaunchPolicyStatusText.Text =
                "Системная диагностика доступна родителям.";

            LaunchPolicyStatusText.Foreground =
                (System.Windows.Media.Brush)
                    FindResource("MutedBrush");
        }

        if (!_canEdit)
        {
            AppLockerStatusText.Text =
                "AppLocker: системная диагностика " +
                "доступна родителям.";

            AppLockerStatusText.Foreground =
                (System.Windows.Media.Brush)
                    FindResource("MutedBrush");
        }

        if (!_canEdit)
        {
            EnforcementPreviewText.Text =
                "PREVIEW MODE — " +
                "системное применение не подключено.";
        }

        BackupStatusText.Visibility =
            isParent

                ? Visibility.Visible

                : Visibility.Collapsed;

        if (!isParent &&
            _historyIsJournal &&
            _historyWindow is not null)
        {
            _historyWindow.Close();
        }

        if (!isParent &&
            _settingsWindow is not null)
        {
            _settingsWindow.Close();
        }

        TrackingButton.IsEnabled =
            _canEdit && _screenTimeInitialized;

        if (!_canEdit &&
            _screenTimeInitialized &&
            !_trackingEnabled)
        {
            SetTrackingEnabled(true);
        }

        LogoutButton.Visibility =
            isParent

                ? Visibility.Visible

                : Visibility.Collapsed;

    }

    private void ClearSession()
    {
        _sessionToken = null;

        if (IsRemoteCatalog)
        {
            InvalidateServiceCatalog();
        }

        ApplyActiveProfile(null);
    }

    private async void Logout_Click(
        object sender,
        RoutedEventArgs e)
    {
        string? token = _sessionToken;

        ClearSession();

        if (string.IsNullOrEmpty(token))
            return;

        try
        {
            ServiceResponse response =
                await _serviceClient.SendProfileAsync(
                    ProfileCommands.Logout,

                    new ProfileRequest(
                        SessionToken: token));

            if (!_closed && !response.Success)
            {
                ConnectionDetails.Text =
                    "Локальный выход выполнен. " +
                    "Worker не подтвердил завершение сессии.";
            }
        }
        catch (Exception)
        {
            if (!_closed)
            {
                ShowOffline();
            }
        }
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
        if (ServiceClient.IsInstalledChild)
            return;

        if (_remoteCatalogBusy)
            return;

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
                _serviceClient,
                _sessionToken,
                _activeProfile)
            {
                Owner = this
            };

            bool? result = window.ShowDialog();

            if (result == true &&
                window.SelectedSessionProfile
                    is ProfileInfo selected)
            {
                if (selected.Role == ProfileRole.Child)
                {
                    _childProfile = selected;

                    ClearSession();
                }
                else
                {
                    _sessionToken =
                        window.SelectedSessionToken;

                    ApplyActiveProfile(null);
                }
            }
            else
            {
                ApplyActiveProfile(null);
            }
        }
        finally
        {
            _profilesOpen = false;
        }

        await RefreshServiceAsync(
            offerSetup: false);
    }

    // ==================== ADD APPLICATION ====================

    private async void AddApplication_Click(
    object sender,
    RoutedEventArgs e)
    {
        if (IsRemoteCatalog)
        {
            await AddServiceApplicationAsync();

            return;
        }

        if (!_canEdit ||
            _applicationStore is null ||
            _catalogBusy ||
            _dayChanging ||
            _closing)
        {
            return;
        }

        _catalogBusy = true;

        try
        {
            var window = new ApplicationCatalogWindow
            {
                Owner = this
            };

            if (window.ShowDialog() != true)
                return;

            if (!_canEdit ||
                _closing ||
                window.SelectedApplication is null)
            {
                return;
            }

            DateOnly today =
                DateOnly.FromDateTime(DateTime.Now);

            if (!await PrepareStorageDayAsync(today))
                return;

            var selected =
                window.SelectedApplication;

            long existingUsage =
                await ReadStoredUsageAsync(
                    selected.FilePath,
                    today);

            if (!_canEdit ||
                _closing ||
                _dayChanging ||
                _storageDay != today ||
                DateOnly.FromDateTime(DateTime.Now) != today)
            {
                return;
            }

            bool added =
                _viewModel.TryAddApplication(selected);

            if (!added)
            {
                MessageBox.Show(
                    this,
                    "Это приложение уже добавлено в список.",
                    "TEENGUARD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            AppRowViewModel row =
                _viewModel.Applications.Last();

            row.RestoreUsage(
                today,
                existingUsage);

            AttachStorageRow(row);

            await SaveStorageAsync();
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
        finally
        {
            _catalogBusy = false;
        }
    }

    // ==================== REMOVE APPLICATION ====================

    private async void RemoveApplication_Click(
    object sender,
    RoutedEventArgs e)
    {
        if (IsRemoteCatalog)
        {
            await RemoveServiceApplicationAsync(sender);

            return;
        }

        if (!_canEdit ||
            _catalogBusy ||
            _dayChanging ||
            _closing)
        {
            return;
        }

        if (sender is not Button button ||
            button.DataContext is not AppRowViewModel application)
        {
            return;
        }

        _catalogBusy = true;

        try
        {
            MessageBoxResult result =
                MessageBox.Show(
                    this,
                    $"Удалить «{application.Name}» из списка TEENGUARD?",
                    "Удаление приложения",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);

            if (result != MessageBoxResult.Yes ||
                !_canEdit ||
                _closing)
            {
                return;
            }

            if (!await SaveStorageAsync())
                return;

            if (!_canEdit ||
                _closing ||
                _dayChanging)
            {
                return;
            }

            if (_viewModel.RemoveApplication(application))
            {
                DetachStorageRow(application);

                ResetUsageSample();

                await SaveStorageAsync();
            }
        }
        catch (Exception ex)
        {
            ShowStorageError(ex);
        }
        finally
        {
            _catalogBusy = false;
        }
    }
}