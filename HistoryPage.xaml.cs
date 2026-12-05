using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using VersionControlNotifyApp.Models;
using VersionControlNotifyApp.Services;

namespace VersionControlNotifyApp;

public sealed class RepositoryFilterItem
{
    public string? RepositoryId { get; }
    public string DisplayName { get; }

    public RepositoryFilterItem(string? repositoryId, string displayName)
    {
        RepositoryId = repositoryId;
        DisplayName = displayName;
    }
}

public sealed class HistoryItemViewModel
{
    public string RepositoryName { get; }
    public string TypeText { get; }
    public string Revision { get; }
    public string ShortRevision { get; }
    public string AuthorDisplay { get; }
    public string DateDisplay { get; }
    public string Message { get; }

    public HistoryItemViewModel(VcsLogEntry entry)
    {
        var loc = App.Current.LocalizationService;
        
        RepositoryName = entry.RepositoryName;
        TypeText = entry.RepositoryType == RepositoryType.Git ? "GIT" : "SVN";
        Revision = entry.Revision;
        ShortRevision = entry.ShortRevision;
        AuthorDisplay = string.IsNullOrWhiteSpace(entry.Author)
            ? loc.GetString("HistoryPage_Author_Unknown")
            : loc.GetString("HistoryPage_Author_Label", entry.Author);
        DateDisplay = entry.Date.LocalDateTime.ToString("yyyy/MM/dd HH:mm:ss");
        Message = string.IsNullOrWhiteSpace(entry.Message)
            ? loc.GetString("HistoryPage_NoMessage")
            : entry.Message;
    }
}

public sealed partial class HistoryPage : Page
{
    private readonly ObservableCollection<HistoryItemViewModel> _items = new();
    private readonly ObservableCollection<RepositoryFilterItem> _filterItems = new();
    private string? _selectedRepositoryId;
    private int _maxEntries = 20;
    private bool _isInitializing = true;
    private CancellationTokenSource? _loadCts;

    public HistoryPage()
    {
        InitializeComponent();
        HistoryListView.ItemsSource = _items;
        RepositoryFilterComboBox.ItemsSource = _filterItems;

        Loaded += HistoryPage_Loaded;
        Unloaded += HistoryPage_Unloaded;
        
        // Subscribe to language changes
        App.Current.LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
    }

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateLocalizedStrings();
            _ = LoadLogsAsync();
        });
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (e.Parameter is string repositoryId && !string.IsNullOrWhiteSpace(repositoryId))
        {
            _selectedRepositoryId = repositoryId;
        }
        else
        {
            _selectedRepositoryId = null;
        }
    }

    private async void HistoryPage_Loaded(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        BackButton.IsEnabled = Frame?.CanGoBack ?? false;
        MaxEntriesNumberBox.Value = _maxEntries;
        LoadRepositoryFilter();
        _isInitializing = false;

        UpdateLocalizedStrings();
        await LoadLogsAsync();
    }

    private void HistoryPage_Unloaded(object sender, RoutedEventArgs e)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
        App.Current.LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
    }

    private void LoadRepositoryFilter()
    {
        var loc = App.Current.LocalizationService;
        _filterItems.Clear();
        _filterItems.Add(new RepositoryFilterItem(null, loc.GetString("HistoryPage_Filter_AllRepositories")));

        foreach (var repo in App.Current.ConfigService.Settings.Repositories)
        {
            string displayName = string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name;
            _filterItems.Add(new RepositoryFilterItem(repo.Id, displayName));
        }

        if (_selectedRepositoryId is not null)
        {
            var match = _filterItems.FirstOrDefault(x => x.RepositoryId == _selectedRepositoryId);
            if (match is not null)
            {
                RepositoryFilterComboBox.SelectedItem = match;
                return;
            }
        }

        RepositoryFilterComboBox.SelectedIndex = 0;
        _selectedRepositoryId = null;
    }

    private void UpdateLocalizedStrings()
    {
        var loc = App.Current.LocalizationService;
        
        // Header
        TitleTextBlock.Text = loc.GetString("HistoryPage_Title");
        DescriptionTextBlock.Text = loc.GetString("HistoryPage_Description");
        ToolTipService.SetToolTip(BackButton, loc.GetString("HistoryPage_BackButton_Tooltip"));
        RefreshText.Text = loc.GetString("HistoryPage_RefreshButton");
        ClearCacheText.Text = loc.GetString("HistoryPage_ClearCacheButton");
        
        // Filter Bar
        FilterRepositoryLabel.Text = loc.GetString("HistoryPage_Filter_Repository");
        FilterMaxEntriesLabel.Text = loc.GetString("HistoryPage_Filter_MaxEntries");
        RepositoryFilterComboBox.PlaceholderText = loc.GetString("HistoryPage_Filter_Placeholder");
        
        ErrorInfoBar.Title = loc.GetString("HistoryPage_Error_Title");
        EmptyTitleTextBlock.Text = loc.GetString("HistoryPage_Empty_Title");
        EmptySubtitleTextBlock.Text = loc.GetString("HistoryPage_Empty_Message");
        
        bool wasInitializing = _isInitializing;
        _isInitializing = true;
        try
        {
            LoadRepositoryFilter();
        }
        finally
        {
            _isInitializing = wasInitializing;
        }
    }

    private async Task LoadLogsAsync(bool clearGitCache = false)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        SetLoadingState(true);
        ErrorInfoBar.IsOpen = false;
        _items.Clear();

        try
        {
            List<RepositoryConfig> targetRepos;
            if (_selectedRepositoryId is not null)
            {
                var repo = App.Current.ConfigService.Settings.Repositories
                    .FirstOrDefault(r => r.Id == _selectedRepositoryId);
                targetRepos = repo is not null ? new List<RepositoryConfig> { repo } : new List<RepositoryConfig>();
            }
            else
            {
                targetRepos = App.Current.ConfigService.Settings.Repositories.ToList();
            }

            if (targetRepos.Count == 0)
            {
                UpdateEmptyState(isLoading: false);
                return;
            }

            if (clearGitCache)
            {
                foreach (var repo in targetRepos)
                {
                    token.ThrowIfCancellationRequested();
                    await App.Current.VcsService.ClearCommitLogCacheAsync(repo, token);
                }
            }

            var allLogs = new List<VcsLogEntry>();
            var errors = new List<string>();

            foreach (var repo in targetRepos)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var logs = await App.Current.VcsService.GetCommitLogsAsync(repo, _maxEntries, token);
                    allLogs.AddRange(logs);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    string name = string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name;
                    errors.Add($"{name}: {ex.Message}");
                }
            }

            token.ThrowIfCancellationRequested();

            foreach (var entry in allLogs
                .OrderByDescending(x => x.Date)
                .Take(_maxEntries))
            {
                _items.Add(new HistoryItemViewModel(entry));
            }

            if (errors.Count > 0)
            {
                ErrorInfoBar.Message = string.Join(Environment.NewLine, errors);
                ErrorInfoBar.IsOpen = true;
            }
        }
        catch (OperationCanceledException)
        {
            // Newer load started or page unloaded
        }
        catch (Exception ex)
        {
            ErrorInfoBar.Message = ex.Message;
            ErrorInfoBar.IsOpen = true;
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                SetLoadingState(false);
                UpdateEmptyState(isLoading: false);
            }
        }
    }

    private void SetLoadingState(bool isLoading)
    {
        var loc = App.Current.LocalizationService;
        RefreshButton.IsEnabled = !isLoading;
        ClearCacheButton.IsEnabled = !isLoading;
        LoadingRing.IsActive = isLoading;
        LoadingRing.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        RefreshIcon.Visibility = isLoading ? Visibility.Collapsed : Visibility.Visible;
        RefreshText.Text = isLoading ? loc.GetString("HistoryPage_Refreshing") : loc.GetString("HistoryPage_RefreshButton");

        if (isLoading)
        {
            EmptyStatePanel.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateEmptyState(bool isLoading)
    {
        if (isLoading || _items.Count > 0)
        {
            EmptyStatePanel.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyStatePanel.Visibility = Visibility.Visible;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (Frame?.CanGoBack == true)
        {
            Frame.GoBack();
        }
    }

    private async void RepositoryFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        if (RepositoryFilterComboBox.SelectedItem is RepositoryFilterItem selected)
        {
            _selectedRepositoryId = selected.RepositoryId;
            await LoadLogsAsync();
        }
    }

    private async void MaxEntriesNumberBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isInitializing || double.IsNaN(args.NewValue))
        {
            return;
        }

        _maxEntries = Math.Clamp((int)args.NewValue, 1, 100);
        await LoadLogsAsync();
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadLogsAsync();
    }

    private async void ClearCacheButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadLogsAsync(clearGitCache: true);
    }
}
