using System;
using System.IO;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using VersionControlNotifyApp.Services;

namespace VersionControlNotifyApp.Services;

public class NotificationService
{
    private bool _isAppNotificationRegistered;
    private TaskbarIcon? _trayIcon;

    public event EventHandler? NotificationClicked;

    public void Initialize(TaskbarIcon? trayIcon = null)
    {
        _trayIcon = trayIcon;

        try
        {
            if (AppNotificationManager.IsSupported())
            {
                AppNotificationManager.Default.Register();
                AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
                _isAppNotificationRegistered = true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"AppNotificationManager registration failed: {ex.Message}");
            _isAppNotificationRegistered = false;
        }
    }

    public void SetTrayIcon(TaskbarIcon trayIcon)
    {
        _trayIcon = trayIcon;
    }

    public void ShowRepositoryUpdated(string repositoryName, string revision, string? detail = null)
    {
        var loc = App.Current.LocalizationService;
        string title = loc.GetString("Notification_RepoUpdated_Title", repositoryName);
        string body = string.IsNullOrWhiteSpace(detail)
            ? loc.GetString("Notification_RepoUpdated_Body", revision)
            : loc.GetString("Notification_RepoUpdated_Body_Detail", detail);

        ShowNotification(title, body);
    }

    public void ShowNotification(string title, string message)
    {
        if (_isAppNotificationRegistered)
        {
            try
            {
                var builder = new AppNotificationBuilder()
                    .AddText(title)
                    .AddText(message);

                string? iconPath = ResolveNotificationIconPath();
                if (iconPath is not null)
                {
                    builder.SetAppLogoOverride(new Uri(iconPath), AppNotificationImageCrop.Default);
                }

                AppNotificationManager.Default.Show(builder.BuildNotification());
                return;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"AppNotificationManager.Show failed: {ex.Message}");
            }
        }

        // Fallback to H.NotifyIcon balloon/toast notification
        try
        {
            if (_trayIcon is not null)
            {
                nint iconHandle = _trayIcon.Icon?.Handle ?? nint.Zero;
                if (iconHandle != nint.Zero)
                {
                    _trayIcon.ShowNotification(title, message, customIconHandle: iconHandle);
                }
                else
                {
                    _trayIcon.ShowNotification(title, message, NotificationIcon.Info);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"TrayIcon.ShowNotification failed: {ex.Message}");
        }
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        NotificationClicked?.Invoke(this, EventArgs.Empty);
    }

    private static string? ResolveNotificationIconPath()
    {
        string pngPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Square150x150Logo.scale-200.png");
        if (File.Exists(pngPath))
        {
            return pngPath;
        }

        string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        return File.Exists(icoPath) ? icoPath : null;
    }

    public void Unregister()
    {
        if (_isAppNotificationRegistered)
        {
            try
            {
                AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
                AppNotificationManager.Default.Unregister();
            }
            catch
            {
                // Ignore cleanup errors
            }
            _isAppNotificationRegistered = false;
        }
    }
}
