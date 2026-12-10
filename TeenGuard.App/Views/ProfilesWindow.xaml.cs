using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TeenGuard.App.Services;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App.Views;

public partial class ProfilesWindow : Window
{
    private readonly ServiceClient _serviceClient;

    private readonly string? _activeToken;

    private readonly ProfileInfo? _activeProfile;

    public string? SelectedSessionToken
    {
        get;
        private set;
    }

    public ProfileInfo? SelectedSessionProfile
    {
        get;
        private set;
    }

    private bool _busy;

    private bool _closed;

    private bool _loaded;

    public ProfilesWindow(
        ServiceClient serviceClient,
        string? activeToken = null,
        ProfileInfo? activeProfile = null)
    {
        _serviceClient = serviceClient;

        _activeToken = activeToken;

        _activeProfile = activeProfile;

        InitializeComponent();

        Closed += (_, _) => _closed = true;
    }

    // ==================== LOAD ====================

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        if (_loaded)
            return;

        _loaded = true;

        await RefreshProfilesAsync();
    }

    private async void RefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshProfilesAsync();
    }

    private Task RefreshProfilesAsync()
    {
        return ExecuteAsync(() =>
            _serviceClient.SendProfileAsync(
                ProfileCommands.List));
    }

    // ==================== INITIALIZE ====================

    private async void InitializeButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        string password =
            OwnerPasswordBox.Password;

        string confirmation =
            OwnerConfirmBox.Password;

        if (!string.Equals(
                password,
                confirmation,
                StringComparison.Ordinal))
        {
            ShowStatus(
                "Введённые пароли не совпадают.",
                false);

            return;
        }

        await ExecuteAsync(() =>
            _serviceClient.SendProfileAsync(
                ProfileCommands.Initialize,

                new ProfileRequest(
                    Password: password)));
    }

    // ==================== SELECT PROFILE ====================

    private void ProfilesCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        UpdateSelectedProfile();
    }

    private void UpdateSelectedProfile()
    {
        if (LoginPasswordPanel is null ||
            LoginPasswordBox is null ||
            LoginButton is null ||
            CreateParentPanel is null)
        {
            return;
        }

        LoginPasswordBox.Clear();

        ProfileInfo? selected =
            ProfilesCombo.SelectedItem
                as ProfileInfo;

        bool isChild =
            selected?.Role == ProfileRole.Child;

        bool isOwner =
            selected?.Role == ProfileRole.Owner &&
            _activeProfile?.Role == ProfileRole.Owner &&
            selected.Id == _activeProfile.Id &&
            !string.IsNullOrEmpty(_activeToken);

        LoginPasswordPanel.Visibility =
            selected is not null && !isChild

                ? Visibility.Visible
                : Visibility.Collapsed;

        LoginButton.IsEnabled =
            selected is not null;

        LoginButton.Content =
            isChild

                ? "Войти как Child"
                : "Войти в профиль";

        CreateParentPanel.Visibility =
            isOwner

                ? Visibility.Visible
                : Visibility.Collapsed;

        ParentPasswordBox.Clear();

        ParentConfirmBox.Clear();
    }

    // ==================== LOGIN ====================

    private async void LoginButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem
            is not ProfileInfo selected)
        {
            ShowStatus(
                "Выберите профиль.",
                false);

            return;
        }

        string? password =
            selected.Role == ProfileRole.Child

                ? null
                : LoginPasswordBox.Password;

        await ExecuteAsync(() =>
            _serviceClient.SendProfileAsync(
                ProfileCommands.Login,

                new ProfileRequest(
                    ProfileId: selected.Id,
                    Password: password)));
    }

    // ==================== CREATE PARENT ====================

    private async void CreateParentButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem
            is not ProfileInfo owner ||
            owner.Role != ProfileRole.Owner)
        {
            ShowStatus(
                "Необходимо выбрать Owner.",
                false);

            return;
        }

        string newPassword =
            ParentPasswordBox.Password;

        string confirmation =
            ParentConfirmBox.Password;

        if (!string.Equals(
                newPassword,
                confirmation,
                StringComparison.Ordinal))
        {
            ShowStatus(
                "Новые пароли не совпадают.",
                false);

            return;
        }

        string ownerPassword =
            LoginPasswordBox.Password;

        string name =
            ParentNameBox.Text;

        await ExecuteAsync(() =>
            _serviceClient.SendProfileAsync(
                ProfileCommands.CreateParent,

                new ProfileRequest(
                    ProfileId: owner.Id,
                    Password: ownerPassword,
                    NewParentName: name,
                    NewParentPassword: newPassword,
                    SessionToken: _activeToken)));
    }

    // ==================== REQUEST HANDLING ====================

    private async Task ExecuteAsync(
        Func<Task<ServiceResponse>> operation)
    {
        if (_busy || _closed)
            return;

        _busy = true;

        RootForm.IsEnabled = false;

        RecoveryPanel.IsEnabled = false;

        ShowStatus(
            "Обработка запроса...",
            true);

        try
        {
            ServiceResponse response =
                await operation();

            if (_closed)
                return;

            ApplyResponse(response);
        }
        catch (Exception)
        {
            if (!_closed)
            {
                ShowStatus(
                    "Не удалось связаться с Worker. " +
                    "Проверьте подключение и обновите профили.",
                    false);
            }
        }
        finally
        {
            _busy = false;

            if (!_closed)
            {
                ClearPasswords();

                RootForm.IsEnabled = true;

                RecoveryPanel.IsEnabled = true;
            }
        }
    }

    private void ApplyResponse(
        ServiceResponse response)
    {
        ProfileReply? result =
            response.Profile;

        if (result is not null)
        {
            Guid? previousId =
                (ProfilesCombo.SelectedItem
                    as ProfileInfo)?.Id;

            InitializePanel.Visibility =
                result.Initialized

                    ? Visibility.Collapsed
                    : Visibility.Visible;

            AccountsPanel.Visibility =
                result.Initialized

                    ? Visibility.Visible
                    : Visibility.Collapsed;

            InitializeButton.IsEnabled =
                response.DraftSaved &&
                !result.Initialized;

            ProfilesCombo.ItemsSource =
                result.Profiles;

            ProfilesCombo.SelectedItem =
                result.Profiles.FirstOrDefault(
                    p => p.Id == previousId)

                ?? result.Profiles.FirstOrDefault(
                    p => p.Id == _activeProfile?.Id)

                ?? result.Profiles.FirstOrDefault(
                    p => p.Role == ProfileRole.Child)

                ?? result.Profiles.FirstOrDefault();

            UpdateSelectedProfile();

            if (!result.Initialized &&
                !response.DraftSaved)
            {
                ShowStatus(
                    "Сначала сохраните первоначальную настройку.",
                    false);

                return;
            }

            RecoveryPanel.Visibility =
                result.Initialized

                ? Visibility.Visible
                : Visibility.Collapsed;

            if (response.Success &&
                result.VerifiedProfile is ProfileInfo verified &&
                !string.IsNullOrWhiteSpace(result.SessionToken))
            {
                SelectedSessionProfile = verified;

                SelectedSessionToken =
                    result.SessionToken;

                ClearPasswords();

                DialogResult = true;

                return;
            }

            if (response.Success &&
                !string.IsNullOrWhiteSpace(result.RecoveryCode))
            {
                MessageBox.Show(
                    this,
                    "Сохраните резервный ключ в безопасном месте.\n\n" +
                    result.RecoveryCode +
                    "\n\nПредыдущий резервный ключ больше не действует.",
                    "TEENGUARD — Recovery Key",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        ShowStatus(
            response.Message,
            response.Success);
    }

    // ==================== UI ====================

    private async void GenerateRecovery_Click(
    object sender,
    RoutedEventArgs e)
    {
        if (_activeProfile?.Role != ProfileRole.Owner ||
            string.IsNullOrEmpty(_activeToken))
        {
            ShowStatus(
                "Требуется сессия Owner.",
                false);

            return;
        }

        var confirmation = MessageBox.Show(
            this,
            "Создать новый резервный ключ? " +
            "Предыдущий ключ станет недействительным.",
            "TEENGUARD",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (confirmation != MessageBoxResult.Yes)
            return;

        string password =
            LoginPasswordBox.Password;

        await ExecuteAsync(() =>
            _serviceClient.SendProfileAsync(
                ProfileCommands.GenerateRecovery,

                new ProfileRequest(
                    ProfileId: _activeProfile.Id,
                    Password: password,
                    SessionToken: _activeToken)));
    }

    private async void RecoverOwner_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_busy || _closed)
            return;

        string password =
            RecoveryPasswordBox.Password;

        if (!string.Equals(
                password,
                RecoveryConfirmBox.Password,
                StringComparison.Ordinal))
        {
            ShowStatus(
                "Новые пароли не совпадают.",
                false);

            return;
        }

        string code =
            RecoveryCodeBox.Password;

        RecoveryPanel.IsEnabled = false;

        try
        {
            await ExecuteAsync(() =>
                _serviceClient.SendProfileAsync(
                    ProfileCommands.RecoverOwner,

                    new ProfileRequest(
                        RecoveryCode: code,
                        NewPassword: password)));
        }
        finally
        {
            if (!_closed)
            {
                RecoveryPanel.IsEnabled = true;
            }
        }
    }

    private void ClearPasswords()
    {
        OwnerPasswordBox.Clear();

        OwnerConfirmBox.Clear();

        LoginPasswordBox.Clear();

        ParentPasswordBox.Clear();

        ParentConfirmBox.Clear();

        RecoveryCodeBox.Clear();

        RecoveryPasswordBox.Clear();

        RecoveryConfirmBox.Clear();
    }

    private void ShowStatus(
        string message,
        bool success)
    {
        StatusText.Text = message;

        StatusText.Foreground =
            (Brush)FindResource(
                success
                    ? "TextBrush"
                    : "BlushedBrick");
    }
}