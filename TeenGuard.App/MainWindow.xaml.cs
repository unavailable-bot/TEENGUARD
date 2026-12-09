using System.Windows;
using System.Windows.Controls;
using TeenGuard.App.ViewModels;
using TeenGuard.App.Views;

namespace TeenGuard.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();

        DataContext = _viewModel;
    }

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