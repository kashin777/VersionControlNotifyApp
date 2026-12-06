using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Input;
using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VersionControlNotifyApp.Models;
using VersionControlNotifyApp.Services;

namespace VersionControlNotifyApp;

public partial class App : Application
{
    private MainWindow? _window;
    private TaskbarIcon? _trayIcon;
    private MenuFlyoutItem? _openSettingsMenuItem;
    private MenuFlyoutItem? _checkNowMenuItem;
    private MenuFlyoutItem? _exitMenuItem;
    private bool _isExiting;
    private DispatcherQueue? _dispatcherQueue;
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
    public LocalizationService LocalizationService { get; }

    public App()
    {
        InitializeComponent();

        ConfigService = new ConfigService();
        LocalizationService = new LocalizationService();
        
        // Apply language from settings
        if (!string.IsNullOrEmpty(ConfigService.Settings.LanguageCode))
        {
            LocalizationService.SetLanguage(ConfigService.Settings.LanguageCode);
        }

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

        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        NotificationService.NotificationClicked += OnNotificationClicked;
        InitializeTrayIcon();
        NotificationService.Initialize(_trayIcon);
        MonitorService.Start();
    }

    private void ActivateExistingInstance()
    {
        // The existing instance will handle activation via its tray icon or window
        // We just need to signal it somehow. For now, we'll rely on the user
        // clicking the tray icon or the existing window being visible.
    }

    private void OnNotificationClicked(object? sender, NotificationClickedEventArgs e)
    {
        string? repositoryId = e.RepositoryId;
        void OpenHistory()
        {
            ShowSettingsWindow();
            if (_window is MainWindow window)
            {
                window.MainFrame.Navigate(typeof(HistoryPage), repositoryId);
            }
        }

        if (_dispatcherQueue?.HasThreadAccess == true)
            OpenHistory();
        else
            _dispatcherQueue?.TryEnqueue(() => OpenHistory());
    }

    private void InitializeTrayIcon()
    {
        var loc = LocalizationService;
        
        _openSettingsMenuItem = new MenuFlyoutItem { Text = loc.GetString("TrayMenu_OpenSettings") };
        _openSettingsMenuItem.Click += OpenSettingsMenuItem_Click;

        _checkNowMenuItem = new MenuFlyoutItem { Text = loc.GetString("TrayMenu_CheckNow") };
        _checkNowMenuItem.Click += CheckNowMenuItem_Click;

        _exitMenuItem = new MenuFlyoutItem { Text = loc.GetString("TrayMenu_Exit") };
        _exitMenuItem.Click += ExitMenuItem_Click;

        var flyout = new MenuFlyout();
        flyout.Items.Add(_openSettingsMenuItem);
        flyout.Items.Add(_checkNowMenuItem);
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(_exitMenuItem);

        _trayIcon = new TaskbarIcon
        {
            ToolTipText = loc.GetString("TrayMenu_Tooltip"),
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
        
        // Subscribe to language changes to update tray icon
        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
    }

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        if (_trayIcon is not null)
        {
            var loc = LocalizationService;
            _trayIcon.ToolTipText = loc.GetString("TrayMenu_Tooltip");
            
            if (_openSettingsMenuItem is not null)
                _openSettingsMenuItem.Text = loc.GetString("TrayMenu_OpenSettings");
            if (_checkNowMenuItem is not null)
                _checkNowMenuItem.Text = loc.GetString("TrayMenu_CheckNow");
            if (_exitMenuItem is not null)
                _exitMenuItem.Text = loc.GetString("TrayMenu_Exit");
        }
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
