using System;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace VersionControlNotifyApp.Services;

public class NotificationService
{
    private bool _isAppNotificationRegistered;
    private TaskbarIcon? _trayIcon;

    public void Initialize(TaskbarIcon? trayIcon = null)
    {
        _trayIcon = trayIcon;

        try
        {
            if (AppNotificationManager.IsSupported())
            {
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

    public void ShowRepositoryUpdated(string repositoryName, string revision, string? detail = null)
    {
        string title = $"リポジトリ更新: {repositoryName}";
        string body = string.IsNullOrWhiteSpace(detail)
            ? $"新しい更新が検出されました ({revision})"
            : $"新しい更新が検出されました ({detail})";

        ShowNotification(title, body);
    }

    public void ShowNotification(string title, string message)
    {
        if (_isAppNotificationRegistered)
        {
            try
            {
                var notification = new AppNotificationBuilder()
                    .AddText(title)
                    .AddText(message)
                    .BuildNotification();

                AppNotificationManager.Default.Show(notification);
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
            _trayIcon?.ShowNotification(title, message, NotificationIcon.Info);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"TrayIcon.ShowNotification failed: {ex.Message}");
        }
    }

    public void Unregister()
    {
        if (_isAppNotificationRegistered)
        {
            try
            {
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
