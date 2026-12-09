using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;
using TeenGuard.App.Models;
using TeenGuard.Core.Models;

namespace TeenGuard.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private string _searchText = string.Empty;

    public ObservableCollection<AppRowViewModel>
        Applications
    { get; } = [];

    public ICollectionView ApplicationsView { get; }

    public string Version => "v0.2.0";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(
                    ref _searchText,
                    value ?? string.Empty))
            {
                ApplicationsView.Refresh();
            }
        }
    }

    public MainViewModel()
    {
        ApplicationsView =
            CollectionViewSource.GetDefaultView(
                Applications);

        ApplicationsView.Filter = FilterApplication;
    }

    // ==================== ADD APPLICATION ====================

    public bool TryAddApplication(
        CatalogEntry application)
    {
        bool alreadyExists = Applications.Any(x =>
            string.Equals(
                x.FilePath,
                application.FilePath,
                StringComparison.OrdinalIgnoreCase));

        if (alreadyExists)
            return false;

        var snapshot = new AppUsageSnapshot(
            application.Name,
            application.Executable,
            UsedMinutes: 0,
            LimitMinutes: 60,
            FilePath: application.FilePath,
            Publisher: application.Publisher);

        var viewModel = new AppRowViewModel(
            snapshot,
            application.Icon);

        Applications.Add(viewModel);

        return true;
    }

    // ==================== REMOVE APPLICATION ====================

    public bool RemoveApplication(
        AppRowViewModel application)
    {
        return Applications.Remove(application);
    }

    // ==================== SEARCH ====================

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
                   StringComparison.OrdinalIgnoreCase)
               ||
               app.FilePath.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase)
               ||
               app.Publisher.Contains(
                   query,
                   StringComparison.OrdinalIgnoreCase);
    }
}