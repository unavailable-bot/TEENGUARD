using System.Windows;
using TeenGuard.App.ViewModels;

namespace TeenGuard.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        DataContext = new MainViewModel();
    }
}