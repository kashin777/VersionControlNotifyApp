using System;
using System.IO;
using H.NotifyIcon;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using VersionControlNotifyApp.Services;

namespace VersionControlNotifyApp.Services;

public sealed class NotificationClickedEventArgs(string? repositoryId) : EventArgs
{
    public string? RepositoryId { get; } = repositoryId;
}

public class NotificationService
{
    private bool _isAppNotificationRegistered;
    private TaskbarIcon? _trayIcon;

    public event EventHandler<NotificationClickedEventArgs>? NotificationClicked;

    public void Initialize(TaskbarIcon? trayIcon = null)
    {
        _trayIcon = trayIcon;

        try
        {
            if (AppNotificationManager.IsSupported())
            {
                AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
                AppNotificationManager.Default.Register();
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

    public void ShowRepositoryUpdated(string repositoryId, string repositoryName, string revision, string? detail = null)
    {
        var loc = App.Current.LocalizationService;
        string title = loc.GetString("Notification_RepoUpdated_Title", repositoryName);
        string body = string.IsNullOrWhiteSpace(detail)
            ? loc.GetString("Notification_RepoUpdated_Body", revision)
            : loc.GetString("Notification_RepoUpdated_Body_Detail", detail);

        ShowNotification(title, body, repositoryId);
    }

    public void ShowNotification(string title, string message, string? repositoryId = null)
    {
        if (_isAppNotificationRegistered)
        {
            try
            {
                var builder = new AppNotificationBuilder()
                    .AddText(title)
                    .AddText(message);

                if (!string.IsNullOrWhiteSpace(repositoryId))
                {
                    builder.AddArgument("repositoryId", repositoryId);
                }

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

        // H.NotifyIcon's WinUI balloon API does not expose a click event. Avoid
        // showing a fallback notification that appears actionable but cannot open history.
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        args.Arguments.TryGetValue("repositoryId", out string? repositoryId);
        NotificationClicked?.Invoke(this, new NotificationClickedEventArgs(repositoryId));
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
