using System;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.Core.Contracts;

namespace TeenGuard.App.Views;

public partial class InitialSetupWindow : Window
{
    private readonly ServiceClient _serviceClient;

    private bool _isSaving;

    private bool _closed;

    public InitialSetupWindow(
        ServiceClient serviceClient)
    {
        InitializeComponent();

        _serviceClient = serviceClient;

        Closed += (_, _) => _closed = true;
    }

    private async void SaveButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_isSaving)
            return;

        ErrorText.Visibility =
            Visibility.Collapsed;

        SetupDraft draft;

        try
        {
            draft = new SetupDraft(
                ParentNameBox.Text,
                ChildNameBox.Text,
                ConsentCheckBox.IsChecked == true)
                .Normalize();
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);

            return;
        }

        SetSaving(true);

        try
        {
            ServiceResponse response =
                await _serviceClient
                    .SaveSetupDraftAsync(draft);

            if (_closed)
                return;

            if (!response.Success)
            {
                ShowError(response.Message);

                return;
            }

            DialogResult = true;
        }
        catch (Exception)
        {
            if (!_closed)
            {
                ShowError(
                    "Не удалось связаться с TeenGuard.Service. " +
                    "Проверьте, запущен ли Worker.");
            }
        }
        finally
        {
            if (!_closed)
                SetSaving(false);
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;

        ErrorText.Visibility =
            Visibility.Visible;
    }

    private void SetSaving(bool value)
    {
        _isSaving = value;

        ParentNameBox.IsEnabled = !value;

        ChildNameBox.IsEnabled = !value;

        ConsentCheckBox.IsEnabled = !value;

        SaveButton.IsEnabled = !value;

        SaveButton.Content = value
            ? "Сохранение..."
            : "Продолжить";
    }
}