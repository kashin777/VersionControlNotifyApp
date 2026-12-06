using System;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VersionControlNotifyApp.Models;
using VersionControlNotifyApp.Services;

namespace VersionControlNotifyApp;

public sealed class RepositoryItemViewModel
{
    public string Id { get; }
    public string DisplayName { get; }
    public string Url { get; }
    public string TypeText { get; }
    public bool IsEnabled { get; }
    public string StatusSummary { get; }
    public string CommitMessage { get; }
    public string FullCommitMessage { get; }
    public Visibility CommitMessageVisibility { get; }
    public string LastError { get; }
    public Visibility ErrorVisibility { get; }
    public string EnableTooltip { get; }
    public string OpenTooltip { get; }
    public string HistoryTooltip { get; }
    public string EditTooltip { get; }
    public string DeleteTooltip { get; }
    public string ReorderTooltip { get; }

    public RepositoryItemViewModel(RepositoryConfig config)
    {
        var loc = App.Current.LocalizationService;
        
        Id = config.Id;
        DisplayName = string.IsNullOrWhiteSpace(config.Name) ? config.Url : config.Name;
        Url = config.Url;
        TypeText = config.Type == RepositoryType.Git ? "GIT" : "SVN";
        IsEnabled = config.IsEnabled;

        string rev = string.IsNullOrWhiteSpace(config.LastCheckedRevision)
            ? loc.GetString("RepoList_Status_NotFetched")
            : (config.LastCheckedRevision.Length > 10
                ? config.LastCheckedRevision[..10]
                : config.LastCheckedRevision);

        string checkedAt = config.LastCheckedAt.HasValue
            ? config.LastCheckedAt.Value.ToString("yyyy/MM/dd HH:mm:ss")
            : loc.GetString("RepoList_Status_NeverChecked");

        StatusSummary = loc.GetString("RepoList_Status_Summary", rev, checkedAt);
        if (string.IsNullOrWhiteSpace(config.LastCheckedCommitMessage))
        {
            CommitMessage = string.Empty;
            FullCommitMessage = string.Empty;
            CommitMessageVisibility = Visibility.Collapsed;
        }
        else
        {
            FullCommitMessage = config.LastCheckedCommitMessage.Trim();
            string firstLine = FullCommitMessage
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? FullCommitMessage;
            CommitMessage = loc.GetString("RepoList_Status_CommitMessage", firstLine);
            CommitMessageVisibility = Visibility.Visible;
        }

        LastError = config.LastError ?? string.Empty;
        ErrorVisibility = string.IsNullOrWhiteSpace(config.LastError)
            ? Visibility.Collapsed
            : Visibility.Visible;

        EnableTooltip = loc.GetString("RepoList_Tooltip_Enabled");
        OpenTooltip = loc.GetString("RepoList_Tooltip_Open");
        HistoryTooltip = loc.GetString("RepoList_Tooltip_History");
        EditTooltip = loc.GetString("RepoList_Tooltip_Edit");
        DeleteTooltip = loc.GetString("RepoList_Tooltip_Delete");
        ReorderTooltip = loc.GetString("RepoList_Tooltip_Reorder");
    }
}

public sealed partial class MainPage : Page
{
    private sealed record LanguageOption(string Code, string DisplayName);

    private readonly ObservableCollection<RepositoryItemViewModel> _items = new();
    private bool _isInitializing = true;

    public MainPage()
    {
        InitializeComponent();
        RepositoryListView.ItemsSource = _items;

        Loaded += MainPage_Loaded;
        Unloaded += MainPage_Unloaded;
        
        // Subscribe to language changes
        App.Current.LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
    }

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(() => UpdateLocalizedStrings());
    }

    private void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        App.Current.MonitorService.StatusChanged += MonitorService_StatusChanged;
        LoadFromConfig();
        UpdateMonitorStatus();
        UpdateLocalizedStrings();
    }

    private void MainPage_Unloaded(object sender, RoutedEventArgs e)
    {
        App.Current.MonitorService.StatusChanged -= MonitorService_StatusChanged;
        App.Current.LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
    }

    private void MonitorService_StatusChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            RefreshRepositoryList();
            UpdateMonitorStatus();
        });
    }

    private void InitializeLanguageComboBox()
    {
        var loc = App.Current.LocalizationService;
        var languages = new[]
        {
            new LanguageOption("auto", loc.GetString("Settings_Language_SystemDefault")),
            new LanguageOption("ja-JP", loc.GetString("Settings_Language_Japanese")),
            new LanguageOption("en-US", loc.GetString("Settings_Language_English"))
        };

        _isInitializing = true;
        LanguageComboBox.ItemsSource = languages;
        var currentLang = App.Current.ConfigService.Settings.LanguageCode;
        int selectedIndex = Array.FindIndex(languages, l => l.Code == currentLang);
        LanguageComboBox.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
        _isInitializing = false;
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || LanguageComboBox.SelectedItem is not { } selected)
        {
            return;
        }

        if (selected is LanguageOption option)
        {
            App.Current.ConfigService.Settings.LanguageCode = option.Code;
            App.Current.ConfigService.SaveSettings();
            App.Current.LocalizationService.SetLanguage(option.Code);
        }
    }

    private void UpdateLocalizedStrings()
    {
        var loc = App.Current.LocalizationService;
        
        TitleTextBlock.Text = loc.GetString("MainPage_Title");
        DescriptionTextBlock.Text = loc.GetString("MainPage_Description");
        CheckNowText.Text = loc.GetString("MainPage_CheckNow");
        AddRepositoryText.Text = loc.GetString("MainPage_AddRepository");
        CheckIntervalLabel.Text = loc.GetString("MainPage_CheckInterval");
        EmptyStateTitleTextBlock.Text = loc.GetString("MainPage_EmptyState_Title");
        EmptyStateDescriptionTextBlock.Text = loc.GetString("MainPage_EmptyState_Description");
        FooterNoteTextBlock.Text = loc.GetString("MainPage_Footer_Note");
        ReorderHintTextBlock.Text = loc.GetString("MainPage_ReorderHint");
        KeepNotificationsCheckBox.Content = loc.GetString("MainPage_KeepNotifications");
        ToolTipService.SetToolTip(KeepNotificationsCheckBox, loc.GetString("MainPage_KeepNotifications_Tooltip"));
        ToolTipService.SetToolTip(LanguageComboBox, loc.GetString("Settings_Language_Description"));
        UpdateExcludeButtonText();
        InitializeLanguageComboBox();
        
        UpdateMonitorStatus();
        RefreshRepositoryList();
    }

    private void LoadFromConfig()
    {
        _isInitializing = true;
        IntervalNumberBox.Value = Math.Max(1, App.Current.ConfigService.Settings.CheckIntervalMinutes);
        KeepNotificationsCheckBox.IsChecked = App.Current.ConfigService.Settings.KeepNotificationsInActionCenter;
        _isInitializing = false;

        RefreshRepositoryList();
    }

    private void RefreshRepositoryList()
    {
        _items.Clear();
        foreach (var repo in App.Current.ConfigService.Settings.Repositories)
        {
            _items.Add(new RepositoryItemViewModel(repo));
        }

        EmptyStatePanel.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateMonitorStatus()
    {
        var loc = App.Current.LocalizationService;
        bool isChecking = App.Current.MonitorService.IsChecking;
        CheckNowButton.IsEnabled = !isChecking;
        CheckingRing.IsActive = isChecking;
        CheckingRing.Visibility = isChecking ? Visibility.Visible : Visibility.Collapsed;
        CheckNowIcon.Visibility = isChecking ? Visibility.Collapsed : Visibility.Visible;
        CheckNowText.Text = isChecking ? loc.GetString("MainPage_Checking") : loc.GetString("MainPage_CheckNow");

        DateTime? lastRun = App.Current.MonitorService.LastRunAt;
        StatusTextBlock.Text = isChecking
            ? loc.GetString("MainPage_Status_Checking")
            : (lastRun.HasValue
                ? loc.GetString("MainPage_Status_LastRun", lastRun.Value.ToString("HH:mm:ss"))
                : loc.GetString("MainPage_Status_Idle"));
    }

    private void KeepNotificationsCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        bool keep = KeepNotificationsCheckBox.IsChecked ?? true;
        if (App.Current.ConfigService.Settings.KeepNotificationsInActionCenter != keep)
        {
            App.Current.ConfigService.Settings.KeepNotificationsInActionCenter = keep;
            App.Current.ConfigService.SaveSettings();
        }
    }

    private void IntervalNumberBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isInitializing || double.IsNaN(args.NewValue))
        {
            return;
        }

        int minutes = Math.Clamp((int)args.NewValue, 1, 1440);
        if (App.Current.ConfigService.Settings.CheckIntervalMinutes != minutes)
        {
            App.Current.ConfigService.Settings.CheckIntervalMinutes = minutes;
            App.Current.ConfigService.SaveSettings();
        }
    }

    private void UpdateExcludeButtonText()
    {
        var loc = App.Current.LocalizationService;
        var settings = App.Current.ConfigService.Settings;
        int count = settings.ExcludedUserIds.Count + settings.ExcludedCommitMessages.Count;
        ExcludeSettingsText.Text = count > 0
            ? loc.GetString("MainPage_ExcludeSettings_Count", count)
            : loc.GetString("MainPage_ExcludeSettings");
        ToolTipService.SetToolTip(ExcludeSettingsButton, loc.GetString("ExcludeDialog_Description"));
    }

    private async void ExcludeSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var loc = App.Current.LocalizationService;
        var settings = App.Current.ConfigService.Settings;

        var descriptionText = new TextBlock
        {
            Text = loc.GetString("ExcludeDialog_Description"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        };

        var userIdsBox = new TextBox
        {
            Header = loc.GetString("ExcludeDialog_UserIdsHeader"),
            PlaceholderText = loc.GetString("ExcludeDialog_UserIdsPlaceholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 90,
            MaxHeight = 160,
            Text = string.Join(Environment.NewLine, settings.ExcludedUserIds)
        };
        ScrollViewer.SetVerticalScrollBarVisibility(userIdsBox, ScrollBarVisibility.Auto);

        var messagesBox = new TextBox
        {
            Header = loc.GetString("ExcludeDialog_MessagesHeader"),
            PlaceholderText = loc.GetString("ExcludeDialog_MessagesPlaceholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 90,
            MaxHeight = 160,
            Text = string.Join(Environment.NewLine, settings.ExcludedCommitMessages)
        };
        ScrollViewer.SetVerticalScrollBarVisibility(messagesBox, ScrollBarVisibility.Auto);

        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        panel.Children.Add(descriptionText);
        panel.Children.Add(userIdsBox);
        panel.Children.Add(messagesBox);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = loc.GetString("ExcludeDialog_Title"),
            Content = panel,
            PrimaryButtonText = loc.GetString("RepoDialog_SaveButton"),
            CloseButtonText = loc.GetString("RepoDialog_CancelButton"),
            DefaultButton = ContentDialogButton.Primary
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        settings.ExcludedUserIds = ParseLines(userIdsBox.Text);
        settings.ExcludedCommitMessages = ParseLines(messagesBox.Text);
        App.Current.ConfigService.SaveSettings();
        UpdateExcludeButtonText();
    }

    private static System.Collections.Generic.List<string> ParseLines(string text)
    {
        return text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async void CheckNowButton_Click(object sender, RoutedEventArgs e)
    {
        await App.Current.MonitorService.CheckAllNowAsync();
    }

    private void RepositoryHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string repositoryId)
        {
            NavigateToHistoryPage(repositoryId);
        }
    }

    private async void RepositoryOpenButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string repositoryId)
        {
            return;
        }

        var repo = App.Current.ConfigService.Settings.Repositories.FirstOrDefault(r => r.Id == repositoryId);
        if (repo is null)
        {
            return;
        }

        if (RepositoryLauncher.TryOpen(repo.Url))
        {
            return;
        }

        var loc = App.Current.LocalizationService;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = loc.GetString("RepoList_Open_Title"),
            Content = loc.GetString("RepoList_Open_Error_Message", repo.Url),
            CloseButtonText = loc.GetString("RepoList_Open_CloseButton")
        };

        await dialog.ShowAsync();
    }

    private void NavigateToHistoryPage(string? repositoryId)
    {
        if (App.Current is App app && app.MainWindow is MainWindow window)
        {
            window.MainFrame.Navigate(typeof(HistoryPage), repositoryId);
        }
    }

    private void RepositoryListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        // ドロップがキャンセルされた場合もここへ来るが、その場合は順序が変わらないため
        // 下の SequenceEqual で何もせずに終了する。
        var repositories = App.Current.ConfigService.Settings.Repositories;
        var ordered = _items
            .Select(item => repositories.FirstOrDefault(r => r.Id == item.Id))
            .Where(repo => repo is not null)
            .Cast<RepositoryConfig>()
            .ToList();

        // 万一リストに表示されていないリポジトリがあっても失わないように末尾へ残す
        ordered.AddRange(repositories.Where(repo => !ordered.Contains(repo)));

        if (ordered.SequenceEqual(repositories))
        {
            return;
        }

        repositories.Clear();
        repositories.AddRange(ordered);
        App.Current.ConfigService.SaveSettings();
    }

    private void RepositoryEnabledCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox checkBox && checkBox.Tag is string id)
        {
            var repo = App.Current.ConfigService.Settings.Repositories.FirstOrDefault(r => r.Id == id);
            if (repo is not null)
            {
                repo.IsEnabled = checkBox.IsChecked ?? true;
                App.Current.ConfigService.SaveSettings();
                RefreshRepositoryList();
            }
        }
    }

    private async void AddRepositoryButton_Click(object sender, RoutedEventArgs e)
    {
        var newRepo = new RepositoryConfig { Type = RepositoryType.Git, IsEnabled = true };
        if (await ShowRepositoryDialogAsync(newRepo, isNew: true))
        {
            App.Current.ConfigService.Settings.Repositories.Add(newRepo);
            App.Current.ConfigService.SaveSettings();
            RefreshRepositoryList();
        }
    }

    private async void EditRepositoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string id)
        {
            var repo = App.Current.ConfigService.Settings.Repositories.FirstOrDefault(r => r.Id == id);
            if (repo is not null && await ShowRepositoryDialogAsync(repo, isNew: false))
            {
                App.Current.ConfigService.SaveSettings();
                RefreshRepositoryList();
            }
        }
    }

    private async void DeleteRepositoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string id)
        {
            var repo = App.Current.ConfigService.Settings.Repositories.FirstOrDefault(r => r.Id == id);
            if (repo is null)
            {
                return;
            }

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = App.Current.LocalizationService.GetString("RepoList_Delete_Title"),
                Content = App.Current.LocalizationService.GetString("RepoList_Delete_Message", string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name),
                PrimaryButtonText = App.Current.LocalizationService.GetString("RepoList_Delete_Button"),
                CloseButtonText = App.Current.LocalizationService.GetString("RepoDialog_CancelButton"),
                DefaultButton = ContentDialogButton.Close
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                App.Current.ConfigService.Settings.Repositories.Remove(repo);
                App.Current.ConfigService.SaveSettings();
                RefreshRepositoryList();
            }
        }
    }

    private async System.Threading.Tasks.Task<bool> ShowRepositoryDialogAsync(RepositoryConfig target, bool isNew)
    {
        var loc = App.Current.LocalizationService;
        var nameBox = new TextBox
        {
            Header = loc.GetString("RepoDialog_NameHeader"),
            PlaceholderText = loc.GetString("RepoDialog_NamePlaceholder"),
            Text = target.Name
        };

        var typeCombo = new ComboBox
        {
            Header = loc.GetString("RepoDialog_TypeHeader"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "Git", "SVN" },
            SelectedIndex = target.Type == RepositoryType.Svn ? 1 : 0
        };

        var urlBox = new TextBox
        {
            Header = loc.GetString("RepoDialog_UrlHeader"),
            PlaceholderText = loc.GetString("RepoDialog_UrlPlaceholder"),
            Text = target.Url
        };

        var usernameBox = new TextBox
        {
            Header = loc.GetString("RepoDialog_UsernameHeader"),
            Text = target.Username
        };

        var passwordBox = new PasswordBox
        {
            Header = loc.GetString("RepoDialog_PasswordHeader"),
            Password = target.Password
        };

        var enabledCheck = new CheckBox
        {
            Content = loc.GetString("RepoDialog_EnabledLabel"),
            IsChecked = target.IsEnabled
        };

        var errorText = new TextBlock
        {
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 400 };
        panel.Children.Add(nameBox);
        panel.Children.Add(typeCombo);
        panel.Children.Add(urlBox);
        panel.Children.Add(usernameBox);
        panel.Children.Add(passwordBox);
        panel.Children.Add(enabledCheck);
        panel.Children.Add(errorText);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = loc.GetString(isNew ? "RepoDialog_AddTitle" : "RepoDialog_EditTitle"),
            Content = panel,
            PrimaryButtonText = loc.GetString("RepoDialog_SaveButton"),
            CloseButtonText = loc.GetString("RepoDialog_CancelButton"),
            DefaultButton = ContentDialogButton.Primary
        };

        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(urlBox.Text))
            {
                errorText.Text = loc.GetString("RepoDialog_Error_UrlRequired");
                errorText.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary)
        {
            return false;
        }

        string url = urlBox.Text.Trim();
        bool urlChanged = !string.Equals(target.Url, url, StringComparison.Ordinal);

        target.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? url : nameBox.Text.Trim();
        target.Type = typeCombo.SelectedIndex == 1 ? RepositoryType.Svn : RepositoryType.Git;
        target.Url = url;
        target.Username = usernameBox.Text.Trim();
        target.Password = passwordBox.Password;
        target.IsEnabled = enabledCheck.IsChecked ?? true;

        if (urlChanged)
        {
            target.LastCheckedRevision = string.Empty;
            target.LastCheckedCommitMessage = string.Empty;
            target.LastCheckedAt = null;
            target.LastError = null;
        }

        return true;
    }
}
