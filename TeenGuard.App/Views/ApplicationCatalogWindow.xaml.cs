using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TeenGuard.App.Models;
using TeenGuard.App.Services;

namespace TeenGuard.App.Views;

public partial class ApplicationCatalogWindow : Window
{
    private readonly ApplicationCatalogService
        _catalogService = new();

    private ICollectionView? _catalogView;

    private bool _isLoading;

    private bool _initialized;

    public CatalogEntry? SelectedApplication
    {
        get;
        private set;
    }

    public ApplicationCatalogWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        if (_initialized)
            return;

        _initialized = true;

        await LoadCatalogAsync();
    }

    private async void RefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await LoadCatalogAsync();
    }

    private async System.Threading.Tasks.Task LoadCatalogAsync()
    {
        if (_isLoading)
            return;

        SetLoading(true);

        StatusText.Text =
            "Поиск установленных приложений...";

        try
        {
            var applications =
                await _catalogService.LoadAsync();

            _catalogView =
                CollectionViewSource.GetDefaultView(
                    applications);

            _catalogView.Filter = FilterApplication;

            CatalogList.ItemsSource = _catalogView;

            CatalogList.SelectedItem = null;

            UpdateCatalogStatus();
        }
        catch (Exception ex)
        {
            StatusText.Text =
                $"Ошибка загрузки: {ex.Message}";
        }
        finally
        {
            SetLoading(false);
        }
    }

    private bool FilterApplication(object item)
    {
        if (item is not CatalogEntry application)
            return false;

        string query = SearchBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(query))
            return true;

        return application.Name.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase)
               ||
               application.Executable.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase)
               ||
               application.FilePath.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase)
               ||
               application.Publisher.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase);
    }

    private void SearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (_catalogView is null)
            return;

        _catalogView.Refresh();

        UpdateCatalogStatus();
    }

    private void UpdateCatalogStatus()
    {
        int count = CatalogList.Items.Count;

        StatusText.Text = count == 0
            ? "Приложения не найдены."
            : $"Найдено приложений: {count}";
    }

    private void CatalogList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        if (CatalogList.SelectedItem
            is CatalogEntry application)
        {
            SelectedPathText.Text =
                application.FilePath;

            AddButton.IsEnabled = !_isLoading;
        }
        else
        {
            SelectedPathText.Text =
                "Приложение не выбрано.";

            AddButton.IsEnabled = false;
        }
    }

    private void AddButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_isLoading)
            return;

        if (CatalogList.SelectedItem
            is not CatalogEntry application)
        {
            return;
        }

        if (!System.IO.File.Exists(
                application.FilePath))
        {
            MessageBox.Show(
                this,
                "Исполняемый файл больше не существует.",
                "TEENGUARD",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        SelectedApplication = application;

        DialogResult = true;
    }

    private async void BrowseButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_isLoading)
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Выберите исполняемый файл",
            Filter = "Приложения (*.exe)|*.exe",
            CheckFileExists = true,
            Multiselect = false,
            DereferenceLinks = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        SetLoading(true);

        try
        {
            CatalogEntry? application =
                await _catalogService
                    .ReadExecutableAsync(
                        dialog.FileName);

            if (!IsLoaded)
                return;

            if (application is null)
            {
                MessageBox.Show(
                    this,
                    "Не удалось прочитать выбранный EXE.",
                    "TEENGUARD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            SelectedApplication = application;

            DialogResult = true;
        }
        catch (Exception ex)
        {
            if (IsLoaded)
            {
                MessageBox.Show(
                    this,
                    ex.Message,
                    "Ошибка каталога",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            SetLoading(false);
        }
    }

    private void SetLoading(bool value)
    {
        _isLoading = value;

        RefreshButton.IsEnabled = !value;

        BrowseButton.IsEnabled = !value;

        SearchBox.IsEnabled = !value;

        CatalogList.IsEnabled = !value;

        LoadingProgress.Visibility = value
            ? Visibility.Visible
            : Visibility.Collapsed;

        UpdateSelection();
    }
}