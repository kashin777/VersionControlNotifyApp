using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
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
    public string LastError { get; }
    public Visibility ErrorVisibility { get; }
    public string EnableTooltip { get; }
    public string OpenTooltip { get; }
    public string HistoryTooltip { get; }
    public string EditTooltip { get; }
    public string DeleteTooltip { get; }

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
        LastError = config.LastError ?? string.Empty;
        ErrorVisibility = string.IsNullOrWhiteSpace(config.LastError)
            ? Visibility.Collapsed
            : Visibility.Visible;

        EnableTooltip = loc.GetString("RepoList_Tooltip_Enabled");
        OpenTooltip = loc.GetString("RepoList_Tooltip_Open");
        HistoryTooltip = loc.GetString("RepoList_Tooltip_History");
        EditTooltip = loc.GetString("RepoList_Tooltip_Edit");
        DeleteTooltip = loc.GetString("RepoList_Tooltip_Delete");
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
        ToolTipService.SetToolTip(LanguageComboBox, loc.GetString("Settings_Language_Description"));
        InitializeLanguageComboBox();
        
        UpdateMonitorStatus();
        RefreshRepositoryList();
    }

    private void LoadFromConfig()
    {
        _isInitializing = true;
        IntervalNumberBox.Value = Math.Max(1, App.Current.ConfigService.Settings.CheckIntervalMinutes);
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

        if (TryOpenRepositoryLocation(repo.Url))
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

    private static bool TryOpenRepositoryLocation(string location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return false;
        }

        string target = location.Trim().Trim('"');

        try
        {
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri))
            {
                if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                    return true;
                }

                if (uri.IsFile)
                {
                    return TryOpenLocalPath(uri.LocalPath);
                }
            }

            return TryOpenLocalPath(target);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryOpenLocalPath(string path)
    {
        string expandedPath = Environment.ExpandEnvironmentVariables(path);
        if (string.IsNullOrWhiteSpace(expandedPath))
        {
            return false;
        }

        try
        {
            if (Directory.Exists(expandedPath))
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                startInfo.ArgumentList.Add(expandedPath);
                Process.Start(startInfo);
                return true;
            }

            if (File.Exists(expandedPath))
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                startInfo.ArgumentList.Add($"/select,{expandedPath}");
                Process.Start(startInfo);
                return true;
            }
        }
        catch (Exception)
        {
            return false;
        }

        return false;
    }

    private void NavigateToHistoryPage(string? repositoryId)
    {
        if (App.Current is App app && app.MainWindow is MainWindow window)
        {
            window.MainFrame.Navigate(typeof(HistoryPage), repositoryId);
        }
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
            target.LastCheckedAt = null;
            target.LastError = null;
        }

        return true;
    }
}
