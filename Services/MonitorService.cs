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

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _isChecking;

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
        if (_loopTask is not null && !_loopTask.IsCompleted)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        _loopTask = RunLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // Restart loop to apply updated interval immediately
        if (_cts is not null)
        {
            Stop();
            Start();
        }
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        // Run initial check shortly after startup
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), token);
            await CheckAllNowAsync(token);

            while (!token.IsCancellationRequested)
            {
                int intervalMinutes = Math.Max(1, _configService.Settings.CheckIntervalMinutes);
                await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), token);
                await CheckAllNowAsync(token);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on stop/restart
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
            List<RepositoryConfig> repos;
            lock (_configService.Settings)
            {
                repos = _configService.Settings.Repositories.Where(r => r.IsEnabled).ToList();
            }

            bool settingsModified = false;

            foreach (var repo in repos)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var result = await _vcsService.GetLatestRevisionAsync(repo, cancellationToken);
                    repo.LastCheckedAt = DateTime.Now;
                    repo.LastError = null;

                    if (string.IsNullOrEmpty(repo.LastCheckedRevision))
                    {
                        repo.LastCheckedRevision = result.LatestRevision;
                        settingsModified = true;
                    }
                    else if (!string.Equals(repo.LastCheckedRevision, result.LatestRevision, StringComparison.Ordinal))
                    {
                        repo.LastCheckedRevision = result.LatestRevision;
                        settingsModified = true;

                        _notificationService.ShowRepositoryUpdated(
                            string.IsNullOrWhiteSpace(repo.Name) ? repo.Url : repo.Name,
                            result.LatestRevision,
                            result.DetailMessage);
                    }
                    else
                    {
                        // Still update LastCheckedAt in persisted settings
                        settingsModified = true;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    repo.LastCheckedAt = DateTime.Now;
                    repo.LastError = ex.Message;
                    System.Diagnostics.Debug.WriteLine($"Error checking {repo.Name} ({repo.Url}): {ex.Message}");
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
        }
        finally
        {
            _isChecking = false;
            _checkLock.Release();
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        _configService.SettingsChanged -= OnSettingsChanged;
        Stop();
        _checkLock.Dispose();
    }
}
