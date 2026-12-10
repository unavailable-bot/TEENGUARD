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

    private bool _busy;

    private bool _closed;

    private bool _loaded;

    public ProfilesWindow(
        ServiceClient serviceClient)
    {
        InitializeComponent();

        _serviceClient = serviceClient;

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
            selected?.Role == ProfileRole.Owner;

        LoginPasswordPanel.Visibility =
            selected is not null && !isChild

                ? Visibility.Visible
                : Visibility.Collapsed;

        LoginButton.IsEnabled =
            selected is not null;

        LoginButton.Content =
            isChild

                ? "Проверить вход Child"
                : "Проверить пароль";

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
                    NewParentPassword: newPassword)));
    }

    // ==================== REQUEST HANDLING ====================

    private async Task ExecuteAsync(
        Func<Task<ServiceResponse>> operation)
    {
        if (_busy || _closed)
            return;

        _busy = true;

        RootForm.IsEnabled = false;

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

            if (response.Success &&
                result.VerifiedProfile
                    is ProfileInfo verified)
            {
                ShowStatus(
                    $"Проверка пройдена: " +
                    $"{verified.DisplayName} " +
                    $"({verified.Role}). " +
                    "Активная сессия ещё не создаётся.",
                    true);

                return;
            }
        }

        ShowStatus(
            response.Message,
            response.Success);
    }

    // ==================== UI ====================

    private void ClearPasswords()
    {
        OwnerPasswordBox.Clear();

        OwnerConfirmBox.Clear();

        LoginPasswordBox.Clear();

        ParentPasswordBox.Clear();

        ParentConfirmBox.Clear();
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