using System;

namespace VersionControlNotifyApp.Models;

public class VcsLogEntry
{
    public string RepositoryId { get; set; } = string.Empty;
    public string RepositoryName { get; set; } = string.Empty;
    public RepositoryType RepositoryType { get; set; }
    public string Revision { get; set; } = string.Empty;
    public string ShortRevision { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string Message { get; set; } = string.Empty;
}
