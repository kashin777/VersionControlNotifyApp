using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public class MonitorService : IDisposable
{
    private readonly ConfigService _configService;
    private readonly VcsService _vcsService;
    private readonly NotificationService _notificationService;
    private readonly SemaphoreSlim _checkLock = new(1, 1);
    private readonly object _loopLock = new();

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _isChecking;
    private bool _disposed;

    public bool IsChecking => _isChecking;
    public DateTime? LastRunAt { get; private set; }

    public event EventHandler? StatusChanged;

    public MonitorService(
        ConfigService configService,
        VcsService vcsService,
        NotificationService notificationService)
    {
        _configService = configService;
        _vcsService = vcsService;
        _notificationService = notificationService;
        _configService.SettingsChanged += OnSettingsChanged;
    }

    public void Start()
    {
        lock (_loopLock)
        {
            if (_disposed)
            {
                return;
            }

            // Always replace the previous loop. The old task may still be
            // unwinding from cancellation, so never use its completion state
            // to decide whether a new loop should be started.
            StopLoopCore();

            var cts = new CancellationTokenSource();
            _cts = cts;
            _loopTask = Task.Run(() => RunLoopAsync(cts.Token));
        }
    }

    public void Stop()
    {
        lock (_loopLock)
        {
            StopLoopCore();
        }
    }

    private void StopLoopCore()
    {
        var cts = _cts;
        var task = _loopTask;
        _cts = null;
        _loopTask = null;

        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed by a previous stop.
        }

        if (task is null || task.IsCompleted)
        {
            cts.Dispose();
        }
        else
        {
            // Dispose only after the loop has actually exited so the running
            // loop never observes a disposed token.
            _ = task.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // Restart loop to apply updated interval immediately
        Start();
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        // Run initial check shortly after startup
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!token.IsCancellationRequested)
        {
            try
            {
                await CheckAllNowAsync(token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // A single failed check must not kill the monitoring loop.
                System.Diagnostics.Debug.WriteLine($"Monitor loop error: {ex}");
            }

            try
            {
                int intervalMinutes = Math.Max(1, _configService.Settings.CheckIntervalMinutes);
                await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public async Task CheckAllNowAsync(CancellationToken cancellationToken = default)
    {
        if (!await _checkLock.WaitAsync(0, cancellationToken))
        {
            return;
        }

        _isChecking = true;
        StatusChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            if (_configService.Settings.IsMonitoringPaused)
            {
                return;
            }

            List<RepositoryConfig> repos;
            List<string> excludedUserIds;
            List<string> excludedCommitMessages;
            lock (_configService.Settings)
            {
                repos = _configService.Settings.Repositories.Where(r => r.IsEnabled).ToList();
                excludedUserIds = _configService.Settings.ExcludedUserIds.ToList();
                excludedCommitMessages = _configService.Settings.ExcludedCommitMessages.ToList();
            }

            bool settingsModified = false;

            foreach (var repo in repos)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_configService.Settings.IsMonitoringPaused)
                {
                    break;
                }

                try
                {
                    var result = await _vcsService.GetLatestRevisionAsync(repo, cancellationToken);
                    if (_configService.Settings.IsMonitoringPaused)
                    {
                        break;
                    }

                    repo.LastCheckedAt = DateTime.Now;
                    repo.LastRevisionAt = result.RevisionDate;
                    repo.LastError = null;

                    bool isNewRevision = false;
                    if (string.IsNullOrEmpty(repo.LastCheckedRevision))
                    {
                        repo.LastCheckedRevision = result.LatestRevision;
                        repo.LastCheckedCommitMessage = result.CommitMessage ?? string.Empty;
                        repo.LastCheckedAuthor = result.Author ?? string.Empty;
                        settingsModified = true;
                        isNewRevision = true;
                    }
                    else if (!string.Equals(repo.LastCheckedRevision, result.LatestRevision, StringComparison.Ordinal))
                    {
                        repo.LastCheckedRevision = result.LatestRevision;
                        repo.LastCheckedCommitMessage = result.CommitMessage ?? string.Empty;
                        repo.LastCheckedAuthor = result.Author ?? string.Empty;
                        settingsModified = true;
                        isNewRevision = true;

                        if (!IsExcluded(result, excludedUserIds, excludedCommitMessages))
                        {
                            string shortRevision = repo.Type == RepositoryType.Svn
                                ? $"r{result.LatestRevision}"
                                : (result.LatestRevision.Length > 7 ? result.LatestRevision[..7] : result.LatestRevision);

                            _notificationService.ShowRepositoryUpdated(
                                repo.Id,
                                string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name,
                                shortRevision,
                                result.CommitMessage);
                        }
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(result.Author) &&
                            !string.Equals(repo.LastCheckedAuthor, result.Author, StringComparison.Ordinal))
                        {
                            repo.LastCheckedAuthor = result.Author;
                        }

                        if (!string.IsNullOrEmpty(result.CommitMessage) &&
                            !string.Equals(repo.LastCheckedCommitMessage, result.CommitMessage, StringComparison.Ordinal))
                        {
                            repo.LastCheckedCommitMessage = result.CommitMessage;
                        }

                        // Still update LastCheckedAt in persisted settings
                        settingsModified = true;
                    }

                    // Record history entry
                    var historyEntry = new RepositoryHistoryEntry
                    {
                        RepositoryId = repo.Id,
                        RepositoryName = string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name,
                        RepositoryUrl = repo.Url,
                        RepositoryType = repo.Type,
                        Revision = result.LatestRevision,
                        DetailMessage = result.DetailMessage,
                        IsNewRevision = isNewRevision,
                        CheckedAt = DateTime.Now
                    };
                    _configService.History.AddEntry(historyEntry);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    if (_configService.Settings.IsMonitoringPaused)
                    {
                        break;
                    }

                    repo.LastCheckedAt = DateTime.Now;
                    repo.LastError = ex.Message;
                    System.Diagnostics.Debug.WriteLine($"Error checking {repo.Name} ({repo.Url}): {ex.Message}");

                    // Record error in history
                    var historyEntry = new RepositoryHistoryEntry
                    {
                        RepositoryId = repo.Id,
                        RepositoryName = string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name,
                        RepositoryUrl = repo.Url,
                        RepositoryType = repo.Type,
                        Revision = string.Empty,
                        DetailMessage = null,
                        IsNewRevision = false,
                        ErrorMessage = ex.Message,
                        CheckedAt = DateTime.Now
                    };
                    _configService.History.AddEntry(historyEntry);
                }
            }

            LastRunAt = DateTime.Now;

            if (settingsModified)
            {
                // Save without triggering OnSettingsChanged loop restart
                _configService.SettingsChanged -= OnSettingsChanged;
                try
                {
                    _configService.SaveSettings();
                }
                finally
                {
                    _configService.SettingsChanged += OnSettingsChanged;
                }
            }

            // Save history
            _configService.SaveHistory();
        }
        finally
        {
            _isChecking = false;
            _checkLock.Release();
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool IsExcluded(
        VcsCheckResult result,
        IReadOnlyList<string> excludedUserIds,
        IReadOnlyList<string> excludedCommitMessages)
    {
        foreach (string userId in excludedUserIds)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                continue;
            }

            string trimmed = userId.Trim();
            if ((!string.IsNullOrWhiteSpace(result.Author) &&
                 string.Equals(result.Author.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(result.AuthorEmail) &&
                 string.Equals(result.AuthorEmail.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(result.CommitMessage))
        {
            foreach (string pattern in excludedCommitMessages)
            {
                if (string.IsNullOrWhiteSpace(pattern))
                {
                    continue;
                }

                if (result.CommitMessage.Contains(pattern.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void Dispose()
    {
        _configService.SettingsChanged -= OnSettingsChanged;
        lock (_loopLock)
        {
            _disposed = true;
            StopLoopCore();
        }
        _checkLock.Dispose();
    }
}
