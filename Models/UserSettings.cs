using System.Collections.Generic;

namespace VersionControlNotifyApp.Models;

public class UserSettings
{
    public int CheckIntervalMinutes { get; set; } = 5;
    public int HistoryLogDisplayCount { get; set; } = 20;
    public List<RepositoryConfig> Repositories { get; set; } = new();
    public string LanguageCode { get; set; } = "auto"; // auto, ja-JP, en-US
    public List<string> ExcludedUserIds { get; set; } = new();
    public List<string> ExcludedCommitMessages { get; set; } = new();
    public bool KeepNotificationsInActionCenter { get; set; } = true;
    public bool IsMonitoringPaused { get; set; }
}
