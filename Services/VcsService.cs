using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using SharpSvn;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public record VcsCheckResult(string LatestRevision, string? DetailMessage = null);

public class VcsService
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> GitCacheLocks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string GitCacheRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VCN",
        "G");

    public Task<VcsCheckResult> GetLatestRevisionAsync(RepositoryConfig config, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            return config.Type switch
            {
                RepositoryType.Git => GetGitLatestRevision(config),
                RepositoryType.Svn => GetSvnLatestRevision(config),
                _ => throw new NotSupportedException($"Unsupported repository type: {config.Type}")
            };
        }, cancellationToken);
    }

    public Task<List<VcsLogEntry>> GetCommitLogsAsync(
        RepositoryConfig config,
        int maxCount = 20,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            return config.Type switch
            {
                RepositoryType.Git => GetGitCommitLogs(config, maxCount, cancellationToken),
                RepositoryType.Svn => GetSvnCommitLogs(config, maxCount),
                _ => throw new NotSupportedException($"Unsupported repository type: {config.Type}")
            };
        }, cancellationToken);
    }

    public Task ClearCommitLogCacheAsync(RepositoryConfig config, CancellationToken cancellationToken = default)
    {
        if (config.Type != RepositoryType.Git)
        {
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            string cacheId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.Id)))[..20];
            string repoCachePath = Path.Combine(GitCacheRoot, cacheId);
            var cacheLock = GitCacheLocks.GetOrAdd(repoCachePath, static _ => new SemaphoreSlim(1, 1));
            cacheLock.Wait(cancellationToken);
            try
            {
                if (Directory.Exists(repoCachePath))
                {
                    DeleteGitCacheDirectory(repoCachePath);
                }
            }
            finally
            {
                cacheLock.Release();
            }
        }, cancellationToken);
    }

    private static void ClearReadOnlyAttributes(string directoryPath)
    {
        foreach (string path in Directory.EnumerateFileSystemEntries(directoryPath, "*", SearchOption.AllDirectories)
            .Prepend(directoryPath))
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    private static void DeleteGitCacheDirectory(string directoryPath)
    {
        ClearReadOnlyAttributes(directoryPath);
        Directory.Delete(directoryPath, recursive: true);
    }

    private static CredentialsHandler? CreateGitCredentialsHandler(RepositoryConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Username))
        {
            return null;
        }

        return (_url, _usernameFromUrl, _types) => new UsernamePasswordCredentials
        {
            Username = config.Username,
            Password = config.Password ?? string.Empty
        };
    }

    private static VcsCheckResult GetGitLatestRevision(RepositoryConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        var credentialsHandler = CreateGitCredentialsHandler(config);
        IEnumerable<Reference> references = credentialsHandler is not null
            ? Repository.ListRemoteReferences(config.Url, credentialsHandler)
            : Repository.ListRemoteReferences(config.Url);

        var refList = references.ToList();
        var headRef = refList.FirstOrDefault(r => string.Equals(r.CanonicalName, "HEAD", StringComparison.OrdinalIgnoreCase));
        var targetRef = headRef?.ResolveToDirectReference()
            ?? refList.FirstOrDefault(r => r.CanonicalName.StartsWith("refs/heads/", StringComparison.OrdinalIgnoreCase))
            ?? refList.FirstOrDefault();

        if (targetRef is null)
        {
            throw new InvalidOperationException("No references found in the remote Git repository.");
        }

        string revision = targetRef.TargetIdentifier;
        string shortHash = revision.Length > 7 ? revision[..7] : revision;
        return new VcsCheckResult(revision, $"Commit: {shortHash}");
    }

    private static List<VcsLogEntry> GetGitCommitLogs(
        RepositoryConfig config,
        int maxCount,
        CancellationToken cancellationToken)
    {
        string cacheId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.Id)))[..20];
        string repoCachePath = Path.Combine(GitCacheRoot, cacheId);
        var cacheLock = GitCacheLocks.GetOrAdd(repoCachePath, static _ => new SemaphoreSlim(1, 1));
        cacheLock.Wait(cancellationToken);
        try
        {
            return GetGitCommitLogsCore(config, maxCount, cancellationToken);
        }
        finally
        {
            cacheLock.Release();
        }
    }

    private static List<VcsLogEntry> GetGitCommitLogsCore(
        RepositoryConfig config,
        int maxCount,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        Directory.CreateDirectory(GitCacheRoot);
        string cacheId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.Id)))[..20];
        string repoCachePath = Path.Combine(GitCacheRoot, cacheId);
        MigrateLegacyGitCache(config.Id, repoCachePath);
        var credentialsHandler = CreateGitCredentialsHandler(config);

        if (!Repository.IsValid(repoCachePath))
        {
            if (Directory.Exists(repoCachePath))
            {
                DeleteGitCacheDirectory(repoCachePath);
            }

            var cloneOptions = new CloneOptions
            {
                IsBare = true
            };
            if (credentialsHandler is not null)
            {
                cloneOptions.FetchOptions.CredentialsProvider = credentialsHandler;
            }

            Repository.Clone(config.Url, repoCachePath, cloneOptions);
        }
        else
        {
            using var repoForFetch = new Repository(repoCachePath);
            var remote = repoForFetch.Network.Remotes["origin"];
            if (remote is not null)
            {
                // Update URL in case it changed
                if (!string.Equals(remote.Url, config.Url, StringComparison.Ordinal))
                {
                    repoForFetch.Network.Remotes.Update("origin", r => r.Url = config.Url);
                }

                var fetchOptions = new FetchOptions();
                if (credentialsHandler is not null)
                {
                    fetchOptions.CredentialsProvider = credentialsHandler;
                }

                var fetchRefSpecs = new[] { "+refs/heads/*:refs/heads/*" };
                Commands.Fetch(repoForFetch, remote.Name, fetchRefSpecs, fetchOptions, null);
            }
        }

        using var repo = new Repository(repoCachePath);
        string repoDisplayName = string.IsNullOrWhiteSpace(config.Name) ? config.Url : config.Name;

        // Resolve target branch commits: HEAD, or main/master/first branch
        IEnumerable<Commit>? commits = null;
        if (repo.Head?.Tip is not null)
        {
            commits = repo.Commits.QueryBy(new CommitFilter
            {
                IncludeReachableFrom = repo.Head,
                SortBy = CommitSortStrategies.Time
            });
        }
        else
        {
            var branch = repo.Branches.FirstOrDefault(b => b.Tip is not null);
            if (branch is not null)
            {
                commits = repo.Commits.QueryBy(new CommitFilter
                {
                    IncludeReachableFrom = branch,
                    SortBy = CommitSortStrategies.Time
                });
            }
        }

        if (commits is null)
        {
            return new List<VcsLogEntry>();
        }

        var logs = new List<VcsLogEntry>();
        foreach (var commit in commits.Take(maxCount))
        {
            cancellationToken.ThrowIfCancellationRequested();
            logs.Add(new VcsLogEntry
            {
                RepositoryId = config.Id,
                RepositoryName = repoDisplayName,
                RepositoryType = RepositoryType.Git,
                Revision = commit.Sha,
                ShortRevision = commit.Sha.Length > 7 ? commit.Sha[..7] : commit.Sha,
                Author = commit.Author.Name,
                Date = commit.Author.When,
                Message = commit.Message.TrimEnd()
            });
        }

        return logs;
    }

    private static void MigrateLegacyGitCache(string repositoryId, string destinationPath)
    {
        if (Directory.Exists(destinationPath))
        {
            return;
        }

        string legacyPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VersionControlNotifyApp",
            "GitCache",
            repositoryId);

        if (!Repository.IsValid(legacyPath))
        {
            return;
        }

        try
        {
            Directory.Move(legacyPath, destinationPath);
        }
        catch (IOException)
        {
            // Keep using the shorter destination and clone there if migration is unavailable.
        }
        catch (UnauthorizedAccessException)
        {
            // Keep using the shorter destination and clone there if migration is unavailable.
        }
    }

    private static SvnClient CreateSvnClient(RepositoryConfig config)
    {
        var client = new SvnClient();

        if (!string.IsNullOrWhiteSpace(config.Username))
        {
            client.Authentication.Clear();
            client.Authentication.DefaultCredentials = new NetworkCredential(
                config.Username,
                config.Password ?? string.Empty);
        }

        return client;
    }

    private static VcsCheckResult GetSvnLatestRevision(RepositoryConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        using var client = CreateSvnClient(config);
        var target = SvnTarget.FromString(config.Url);
        client.GetInfo(target, out SvnInfoEventArgs info);

        long latestRev = info.LastChangeRevision > 0 ? info.LastChangeRevision : info.Revision;
        string? detail = !string.IsNullOrWhiteSpace(info.LastChangeAuthor)
            ? $"r{latestRev} by {info.LastChangeAuthor}"
            : $"r{latestRev}";

        return new VcsCheckResult(latestRev.ToString(), detail);
    }

    private static List<VcsLogEntry> GetSvnCommitLogs(RepositoryConfig config, int maxCount)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        using var client = CreateSvnClient(config);
        var args = new SvnLogArgs
        {
            Limit = maxCount
        };

        Collection<SvnLogEventArgs> logItems;
        if (Uri.TryCreate(config.Url, UriKind.Absolute, out var targetUri))
        {
            client.GetLog(targetUri, args, out logItems);
        }
        else
        {
            client.GetLog(config.Url, args, out logItems);
        }

        string repoDisplayName = string.IsNullOrWhiteSpace(config.Name) ? config.Url : config.Name;
        var logs = new List<VcsLogEntry>(logItems.Count);

        foreach (var item in logItems)
        {
            logs.Add(new VcsLogEntry
            {
                RepositoryId = config.Id,
                RepositoryName = repoDisplayName,
                RepositoryType = RepositoryType.Svn,
                Revision = item.Revision.ToString(),
                ShortRevision = $"r{item.Revision}",
                Author = item.Author ?? string.Empty,
                Date = new DateTimeOffset(item.Time.ToLocalTime()),
                Message = (item.LogMessage ?? string.Empty).TrimEnd()
            });
        }

        return logs;
    }
}
