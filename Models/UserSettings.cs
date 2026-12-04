using System.Collections.Generic;

namespace VersionControlNotifyApp.Models;

public class UserSettings
{
    public int CheckIntervalMinutes { get; set; } = 5;
    public List<RepositoryConfig> Repositories { get; set; } = new();
}
