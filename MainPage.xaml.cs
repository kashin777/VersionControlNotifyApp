using System;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VersionControlNotifyApp.Models;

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

    public RepositoryItemViewModel(RepositoryConfig config)
    {
        Id = config.Id;
        DisplayName = string.IsNullOrWhiteSpace(config.Name) ? config.Url : config.Name;
        Url = config.Url;
        TypeText = config.Type == RepositoryType.Git ? "GIT" : "SVN";
        IsEnabled = config.IsEnabled;

        string rev = string.IsNullOrWhiteSpace(config.LastCheckedRevision)
            ? "未取得"
            : (config.LastCheckedRevision.Length > 10
                ? config.LastCheckedRevision[..10]
                : config.LastCheckedRevision);

        string checkedAt = config.LastCheckedAt.HasValue
            ? config.LastCheckedAt.Value.ToString("yyyy/MM/dd HH:mm:ss")
            : "未チェック";

        StatusSummary = $"最新リビジョン: {rev}  |  最終確認: {checkedAt}";
        LastError = config.LastError ?? string.Empty;
        ErrorVisibility = string.IsNullOrWhiteSpace(config.LastError)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }
}

public sealed partial class MainPage : Page
{
    private readonly ObservableCollection<RepositoryItemViewModel> _items = new();
    private bool _isInitializing = true;

    public MainPage()
    {
        InitializeComponent();
        RepositoryListView.ItemsSource = _items;

        Loaded += MainPage_Loaded;
        Unloaded += MainPage_Unloaded;
    }

    private void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        App.Current.MonitorService.StatusChanged += MonitorService_StatusChanged;
        LoadFromConfig();
        UpdateMonitorStatus();
    }

    private void MainPage_Unloaded(object sender, RoutedEventArgs e)
    {
        App.Current.MonitorService.StatusChanged -= MonitorService_StatusChanged;
    }

    private void MonitorService_StatusChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            RefreshRepositoryList();
            UpdateMonitorStatus();
        });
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
        bool isChecking = App.Current.MonitorService.IsChecking;
        CheckNowButton.IsEnabled = !isChecking;
        CheckingRing.IsActive = isChecking;
        CheckingRing.Visibility = isChecking ? Visibility.Visible : Visibility.Collapsed;
        CheckNowIcon.Visibility = isChecking ? Visibility.Collapsed : Visibility.Visible;
        CheckNowText.Text = isChecking ? "チェック中..." : "今すぐチェック";

        DateTime? lastRun = App.Current.MonitorService.LastRunAt;
        StatusTextBlock.Text = isChecking
            ? "リモートリポジトリを確認しています..."
            : (lastRun.HasValue
                ? $"最終一括チェック: {lastRun.Value:HH:mm:ss}"
                : "待機中");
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
                Title = "リポジトリの削除",
                Content = $"「{(string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name)}」を監視リストから削除しますか？",
                PrimaryButtonText = "削除",
                CloseButtonText = "キャンセル",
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
        var nameBox = new TextBox
        {
            Header = "表示名",
            PlaceholderText = "例: MyProject",
            Text = target.Name
        };

        var typeCombo = new ComboBox
        {
            Header = "リポジトリ種別",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "Git", "SVN" },
            SelectedIndex = target.Type == RepositoryType.Svn ? 1 : 0
        };

        var urlBox = new TextBox
        {
            Header = "リポジトリ URL",
            PlaceholderText = "https://github.com/user/repo.git",
            Text = target.Url
        };

        var usernameBox = new TextBox
        {
            Header = "ユーザー名 / ID（認証が必要な場合）",
            Text = target.Username
        };

        var passwordBox = new PasswordBox
        {
            Header = "パスワード / トークン（平文で保存されます）",
            Password = target.Password
        };

        var enabledCheck = new CheckBox
        {
            Content = "監視を有効にする",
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
            Title = isNew ? "リポジトリの追加" : "リポジトリの編集",
            Content = panel,
            PrimaryButtonText = "保存",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary
        };

        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(urlBox.Text))
            {
                errorText.Text = "リポジトリ URL を入力してください。";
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
