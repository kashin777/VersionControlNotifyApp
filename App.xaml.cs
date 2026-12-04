using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Input;
using H.NotifyIcon;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VersionControlNotifyApp.Services;

namespace VersionControlNotifyApp;

public partial class App : Application
{
    private MainWindow? _window;
    private TaskbarIcon? _trayIcon;
    private bool _isExiting;
    private Mutex? _singleInstanceMutex;
    private const string MutexName = "Global\\VersionControlNotifyApp_SingleInstance";

    public MainWindow? MainWindow => _window;

    [ModuleInitializer]
    internal static void InitializeAppRuntimeBaseDirectory()
    {
        Environment.SetEnvironmentVariable("MICROSOFT_WINDOWSAPPRUNTIME_BASE_DIRECTORY", AppContext.BaseDirectory);
    }

    public static new App Current => (App)Application.Current;

    public ConfigService ConfigService { get; }
    public VcsService VcsService { get; }
    public NotificationService NotificationService { get; }
    public MonitorService MonitorService { get; }

    public App()
    {
        InitializeComponent();

        ConfigService = new ConfigService();
        VcsService = new VcsService();
        NotificationService = new NotificationService();
        MonitorService = new MonitorService(ConfigService, VcsService, NotificationService);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Check for single instance
        bool createdNew;
        _singleInstanceMutex = new Mutex(true, MutexName, out createdNew);
        
        if (!createdNew)
        {
            // Another instance is already running - activate the existing window and exit
            System.Diagnostics.Debug.WriteLine("Another instance is already running. Activating existing window.");
            ActivateExistingInstance();
            Exit();
            return;
        }

        InitializeTrayIcon();
        NotificationService.Initialize(_trayIcon);
        NotificationService.NotificationClicked += OnNotificationClicked;
        MonitorService.Start();
    }

    private void ActivateExistingInstance()
    {
        // The existing instance will handle activation via its tray icon or window
        // We just need to signal it somehow. For now, we'll rely on the user
        // clicking the tray icon or the existing window being visible.
    }

    private void OnNotificationClicked(object? sender, EventArgs e)
    {
        ShowSettingsWindow();
        if (_window is MainWindow window)
        {
            window.MainFrame.Navigate(typeof(HistoryPage));
        }
    }

    private void InitializeTrayIcon()
    {
        var openItem = new MenuFlyoutItem { Text = "設定を開く" };
        openItem.Click += OpenSettingsMenuItem_Click;

        var checkItem = new MenuFlyoutItem { Text = "今すぐチェック" };
        checkItem.Click += CheckNowMenuItem_Click;

        var exitItem = new MenuFlyoutItem { Text = "終了" };
        exitItem.Click += ExitMenuItem_Click;

        var flyout = new MenuFlyout();
        flyout.Items.Add(openItem);
        flyout.Items.Add(checkItem);
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(exitItem);

        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "VersionControlNotifyApp - リポジトリ監視中",
            NoLeftClickDelay = true,
            ContextMenuMode = ContextMenuMode.SecondWindow,
            ContextFlyout = flyout,
            DoubleClickCommand = new RelayCommand(ShowSettingsWindow)
        };

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            _trayIcon.Icon = new System.Drawing.Icon(iconPath);
        }

        _trayIcon.ForceCreate(enablesEfficiencyMode: false);
    }

    public void ShowSettingsWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow();
            _window.AppWindow.Closing += (sender, args) =>
            {
                if (!_isExiting)
                {
                    args.Cancel = true;
                    _window.Hide();
                }
            };
        }

        _window.Show();
        _window.Activate();
    }

    private void OpenSettingsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        ShowSettingsWindow();
    }

    private async void CheckNowMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await MonitorService.CheckAllNowAsync();
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        _isExiting = true;
        MonitorService.Dispose();
        NotificationService.Unregister();
        _trayIcon?.Dispose();
        _window?.Close();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Exit();
    }

    private sealed class RelayCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
