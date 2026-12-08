using System;
using System.Text.Json.Serialization;

namespace VersionControlNotifyApp.Models;

public enum RepositoryType
{
    Git,
    Svn
}

public class RepositoryConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public RepositoryType Type { get; set; }
    public string Url { get; set; } = string.Empty;
    public string GitBranch { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string LastCheckedRevision { get; set; } = string.Empty;
    public string LastCheckedCommitMessage { get; set; } = string.Empty;
    public string LastCheckedAuthor { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public DateTime? LastCheckedAt { get; set; }
    public DateTime? LastRevisionAt { get; set; }

    [JsonIgnore]
    public string? LastError { get; set; }
}
