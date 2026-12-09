using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using TeenGuard.Core.Models;

namespace TeenGuard.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private string _searchText = string.Empty;

    public ObservableCollection<AppRowViewModel> Applications { get; }

    public ICollectionView ApplicationsView { get; }

    public string Version => "v0.1.0";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
                ApplicationsView.Refresh();
        }
    }

    public MainViewModel()
    {
        Applications =
        [
            new AppRowViewModel(
                new AppUsageSnapshot(
                    "Roblox",
                    "RobloxPlayerBeta.exe",
                    48,
                    60)),

            new AppRowViewModel(
                new AppUsageSnapshot(
                    "Minecraft",
                    "Minecraft.Windows.exe",
                    75,
                    60)),

            new AppRowViewModel(
                new AppUsageSnapshot(
                    "Fortnite",
                    "FortniteClient-Win64-Shipping.exe",
                    0,
                    120))
        ];

        ApplicationsView =
            CollectionViewSource.GetDefaultView(Applications);

        ApplicationsView.Filter = FilterApplication;
    }

    private bool FilterApplication(object item)
    {
        if (item is not AppRowViewModel app)
            return false;

        if (string.IsNullOrWhiteSpace(SearchText))
            return true;

        string query = SearchText.Trim();

        return app.Name.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase)
               ||
               app.Executable.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase);
    }
}