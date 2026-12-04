using System;
using System.Text.Json.Serialization;

namespace VersionControlNotifyApp.Models;

public class RepositoryHistoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string RepositoryId { get; set; } = string.Empty;
    public string RepositoryName { get; set; } = string.Empty;
    public string RepositoryUrl { get; set; } = string.Empty;
    public RepositoryType RepositoryType { get; set; }
    public string Revision { get; set; } = string.Empty;
    public string? DetailMessage { get; set; }
    public bool IsNewRevision { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CheckedAt { get; set; } = DateTime.Now;
}

public class RepositoryHistory
{
    private const int DefaultMaxEntries = 10;
    
    [JsonIgnore]
    public int MaxEntries { get; set; } = DefaultMaxEntries;
    
    public List<RepositoryHistoryEntry> Entries { get; set; } = new();
    
    public void AddEntry(RepositoryHistoryEntry entry)
    {
        Entries.Insert(0, entry);
        
        // Keep only the latest MaxEntries
        while (Entries.Count > MaxEntries)
        {
            Entries.RemoveAt(Entries.Count - 1);
        }
    }
    
    public List<RepositoryHistoryEntry> GetEntriesForRepository(string repositoryId, int count = DefaultMaxEntries)
    {
        return Entries
            .Where(e => e.RepositoryId == repositoryId)
            .Take(count)
            .ToList();
    }
    
    public List<RepositoryHistoryEntry> GetAllEntries(int count = DefaultMaxEntries)
    {
        return Entries.Take(count).ToList();
    }
}