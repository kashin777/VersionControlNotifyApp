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
        RepositoryName = entry.RepositoryName;
        TypeText = entry.RepositoryType == RepositoryType.Git ? "GIT" : "SVN";
        Revision = entry.Revision;
        ShortRevision = entry.ShortRevision;
        AuthorDisplay = string.IsNullOrWhiteSpace(entry.Author) ? "作成者不明" : $"作成者: {entry.Author}";
        DateDisplay = entry.Date.LocalDateTime.ToString("yyyy/MM/dd HH:mm:ss");
        Message = string.IsNullOrWhiteSpace(entry.Message) ? "(コミットメッセージなし)" : entry.Message;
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

        await LoadLogsAsync();
    }

    private void HistoryPage_Unloaded(object sender, RoutedEventArgs e)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
    }

    private void LoadRepositoryFilter()
    {
        _filterItems.Clear();
        _filterItems.Add(new RepositoryFilterItem(null, "すべてのリポジトリ"));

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

    private async Task LoadLogsAsync()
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
        RefreshButton.IsEnabled = !isLoading;
        LoadingRing.IsActive = isLoading;
        LoadingRing.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        RefreshIcon.Visibility = isLoading ? Visibility.Collapsed : Visibility.Visible;
        RefreshText.Text = isLoading ? "取得中..." : "最新のログを取得";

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
}
