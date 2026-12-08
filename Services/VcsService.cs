using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using SharpSvn;
using SharpSvn.Security;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public record VcsCheckResult(
    string LatestRevision,
    string? DetailMessage = null,
    string? CommitMessage = null,
    string? Author = null,
    string? AuthorEmail = null,
    DateTime? RevisionDate = null);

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
                RepositoryType.Git => GetGitLatestRevision(config, cancellationToken),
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

    public Task<List<string>> GetGitBranchesAsync(
        string url,
        string username = "",
        string password = "",
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("Repository URL is empty.");
            }

            var config = new RepositoryConfig { Url = url.Trim(), Username = username.Trim(), Password = password };
            var credentialsHandler = CreateGitCredentialsHandler(config);
            var references = ExecuteGitOperationWithRetry(
                () => credentialsHandler is not null
                    ? Repository.ListRemoteReferences(config.Url, credentialsHandler)
                    : Repository.ListRemoteReferences(config.Url),
                cancellationToken).ToList();

            string? headBranch = references
                .FirstOrDefault(r => string.Equals(r.CanonicalName, "HEAD", StringComparison.OrdinalIgnoreCase))?
                .ResolveToDirectReference()?.CanonicalName;
            const string branchPrefix = "refs/heads/";
            var branches = references
                .Where(r => r.CanonicalName.StartsWith(branchPrefix, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.CanonicalName[branchPrefix.Length..])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(branch => string.Equals($"{branchPrefix}{branch}", headBranch, StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(branch => branch, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (branches.Count == 0)
            {
                throw new InvalidOperationException("No branches found in the remote Git repository.");
            }

            return branches;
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

    // Windows Schannel reports a combination of CERT_TRUST_IS_OFFLINE_REVOCATION
    // and CERT_TRUST_REVOCATION_STATUS_UNKNOWN (0x01000040) when the CRL/OCSP
    // endpoint cannot be reached. libgit2 does not handle the combined value and
    // surfaces it as "unknown certificate lookup failure: 16777280".
    private const string OfflineRevocationErrorCode = "16777280";

    private static bool IsTransientCertificateLookupFailure(Exception exception)
    {
        if (exception is not LibGit2SharpException)
        {
            return false;
        }

        string message = exception.Message;
        if (message.Contains(OfflineRevocationErrorCode, StringComparison.Ordinal) &&
            message.Contains("certificate", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return message.Contains("certificate revocation is offline", StringComparison.OrdinalIgnoreCase)
            || message.Contains("certificate revocation status could not be verified", StringComparison.OrdinalIgnoreCase);
    }

    private static T ExecuteGitOperationWithRetry<T>(
        Func<T> operation,
        CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return operation();
            }
            catch (Exception ex) when (attempt < maxAttempts && IsTransientCertificateLookupFailure(ex))
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Transient certificate lookup failure (attempt {attempt}/{maxAttempts}): {ex.Message}");

                TimeSpan delay = attempt == 1 ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(5);
                if (cancellationToken.WaitHandle.WaitOne(delay))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
        }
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

    private static VcsCheckResult GetGitLatestRevision(RepositoryConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        var credentialsHandler = CreateGitCredentialsHandler(config);
        IEnumerable<Reference> references = ExecuteGitOperationWithRetry(
            () => credentialsHandler is not null
                ? Repository.ListRemoteReferences(config.Url, credentialsHandler)
                : Repository.ListRemoteReferences(config.Url),
            cancellationToken);

        var refList = references.ToList();
        var headRef = refList.FirstOrDefault(r => string.Equals(r.CanonicalName, "HEAD", StringComparison.OrdinalIgnoreCase));
        Reference? targetRef;
        if (!string.IsNullOrWhiteSpace(config.GitBranch))
        {
            string requestedBranchRef = $"refs/heads/{config.GitBranch}";
            targetRef = refList.FirstOrDefault(r => string.Equals(r.CanonicalName, requestedBranchRef, StringComparison.Ordinal));
            if (targetRef is null)
            {
                throw new InvalidOperationException($"Git branch '{config.GitBranch}' was not found in the remote repository.");
            }
        }
        else
        {
            // Older settings have no GitBranch value; keep monitoring the remote default HEAD.
            targetRef = headRef?.ResolveToDirectReference()
                ?? refList.FirstOrDefault(r => r.CanonicalName.StartsWith("refs/heads/", StringComparison.OrdinalIgnoreCase))
                ?? refList.FirstOrDefault();
        }

        if (targetRef is null)
        {
            throw new InvalidOperationException("No references found in the remote Git repository.");
        }

        string revision = targetRef.TargetIdentifier;
        string shortHash = revision.Length > 7 ? revision[..7] : revision;

        if (string.Equals(config.LastCheckedRevision, revision, StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(config.LastCheckedCommitMessage) &&
            !string.IsNullOrEmpty(config.LastCheckedAuthor) &&
            config.LastRevisionAt.HasValue)
        {
            return new VcsCheckResult(revision, $"Commit: {shortHash}", config.LastCheckedCommitMessage, config.LastCheckedAuthor, RevisionDate: config.LastRevisionAt);
        }

        string? commitMessage = null;
        string? author = null;
        string? authorEmail = null;
        DateTime? revisionDate = null;

        try
        {
            string repoCachePath = GetGitCachePath(config.Id);
            var cacheLock = GitCacheLocks.GetOrAdd(repoCachePath, static _ => new SemaphoreSlim(1, 1));
            cacheLock.Wait(cancellationToken);
            try
            {
                EnsureGitCacheUpdated(config, repoCachePath, cancellationToken);
                using var repo = new Repository(repoCachePath);
                var commit = repo.Lookup<Commit>(revision);
                if (commit is not null)
                {
                    commitMessage = commit.Message.TrimEnd();
                    author = commit.Author.Name;
                    authorEmail = commit.Author.Email;
                    revisionDate = commit.Author.When.LocalDateTime;
                }
            }
            finally
            {
                cacheLock.Release();
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to fetch Git commit metadata for {config.Url}: {ex.Message}");
        }

        return new VcsCheckResult(revision, $"Commit: {shortHash}", commitMessage, author, authorEmail, revisionDate);
    }

    private static string GetGitCachePath(string repositoryId)
    {
        string cacheId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(repositoryId)))[..20];
        return Path.Combine(GitCacheRoot, cacheId);
    }

    private static List<VcsLogEntry> GetGitCommitLogs(
        RepositoryConfig config,
        int maxCount,
        CancellationToken cancellationToken)
    {
        string repoCachePath = GetGitCachePath(config.Id);
        var cacheLock = GitCacheLocks.GetOrAdd(repoCachePath, static _ => new SemaphoreSlim(1, 1));
        cacheLock.Wait(cancellationToken);
        try
        {
            return GetGitCommitLogsCore(config, repoCachePath, maxCount, cancellationToken);
        }
        finally
        {
            cacheLock.Release();
        }
    }

    private static void EnsureGitCacheUpdated(
        RepositoryConfig config,
        string repoCachePath,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(GitCacheRoot);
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

            ExecuteGitOperationWithRetry(
                () =>
                {
                    // A failed clone can leave a partial cache behind; start clean on retry.
                    if (Directory.Exists(repoCachePath))
                    {
                        DeleteGitCacheDirectory(repoCachePath);
                    }

                    Repository.Clone(config.Url, repoCachePath, cloneOptions);
                    return true;
                },
                cancellationToken);
        }

        // A bare clone can leave the remote's default HEAD available without
        // creating a local branch for every head. Fetch heads explicitly after
        // both a fresh clone and cache refresh so selected branch names resolve
        // consistently after cache deletion.
        using (var repoForFetch = new Repository(repoCachePath))
        {
            var remote = repoForFetch.Network.Remotes["origin"];
            if (remote is null)
            {
                throw new InvalidOperationException("The Git cache does not have an origin remote.");
            }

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
            ExecuteGitOperationWithRetry(
                () =>
                {
                    Commands.Fetch(repoForFetch, remote.Name, fetchRefSpecs, fetchOptions, null);
                    return true;
                },
                cancellationToken);
        }
    }

    private static List<VcsLogEntry> GetGitCommitLogsCore(
        RepositoryConfig config,
        string repoCachePath,
        int maxCount,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        EnsureGitCacheUpdated(config, repoCachePath, cancellationToken);

        using var repo = new Repository(repoCachePath);
        string repoDisplayName = string.IsNullOrWhiteSpace(config.Name) ? config.Url : config.Name;

        // Older settings have no GitBranch value; read logs from the cache's HEAD.
        IEnumerable<Commit>? commits = null;
        if (!string.IsNullOrWhiteSpace(config.GitBranch))
        {
            var selectedBranch = repo.Branches.FirstOrDefault(branch =>
                string.Equals(branch.FriendlyName, config.GitBranch, StringComparison.Ordinal));
            if (selectedBranch?.Tip is null)
            {
                throw new InvalidOperationException($"Git branch '{config.GitBranch}' was not found in the cached repository.");
            }

            commits = repo.Commits.QueryBy(new CommitFilter
            {
                IncludeReachableFrom = selectedBranch,
                SortBy = CommitSortStrategies.Time
            });
        }
        else if (repo.Head?.Tip is not null)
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

        client.Authentication.SslServerTrustHandlers += ValidateSvnServerCertificateWithWindowsStore;

        return client;
    }

    private static void ValidateSvnServerCertificateWithWindowsStore(
        object? sender,
        SvnSslServerTrustEventArgs args)
    {
        // Only substitute Windows chain validation for Subversion's unknown-CA failure.
        // Expiry, hostname mismatch, and other certificate errors remain rejected.
        const SvnCertificateTrustFailures unknownAuthority =
            SvnCertificateTrustFailures.UnknownCertificateAuthority;
        if ((args.Failures & unknownAuthority) == 0 || (args.Failures & ~unknownAuthority) != 0)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Windows certificate validation did not handle SVN trust failures: {args.Failures}");
            return;
        }

        try
        {
            string encodedCertificate = args.CertificateValue
                .Replace("-----BEGIN CERTIFICATE-----", string.Empty, StringComparison.Ordinal)
                .Replace("-----END CERTIFICATE-----", string.Empty, StringComparison.Ordinal);
            byte[] certificateBytes = Convert.FromBase64String(
                new string(encodedCertificate.Where(c => !char.IsWhiteSpace(c)).ToArray()));

            using X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(certificateBytes);
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1")); // TLS server authentication

            if (chain.Build(certificate))
            {
                args.AcceptedFailures = unknownAuthority;
            }
            else
            {
                System.Diagnostics.Debug.WriteLine(
                    "Windows certificate chain validation failed: " +
                    string.Join(", ", chain.ChainStatus.Select(status => status.Status.ToString())));
            }
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            System.Diagnostics.Debug.WriteLine($"Windows certificate chain validation failed: {ex.Message}");
        }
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
        string revString = latestRev.ToString();
        string? author = info.LastChangeAuthor;
        string? detail = !string.IsNullOrWhiteSpace(author)
            ? $"r{latestRev} by {author}"
            : $"r{latestRev}";

        if (string.Equals(config.LastCheckedRevision, revString, StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(config.LastCheckedCommitMessage) &&
            config.LastRevisionAt.HasValue)
        {
            return new VcsCheckResult(revString, detail, config.LastCheckedCommitMessage, author, RevisionDate: config.LastRevisionAt);
        }

        string? commitMessage = null;
        DateTime? revisionDate = null;
        try
        {
            var args = new SvnLogArgs { Limit = 1 };
            Collection<SvnLogEventArgs> logItems;
            if (Uri.TryCreate(config.Url, UriKind.Absolute, out var targetUri))
            {
                client.GetLog(targetUri, args, out logItems);
            }
            else
            {
                client.GetLog(config.Url, args, out logItems);
            }

            if (logItems.Count > 0)
            {
                commitMessage = (logItems[0].LogMessage ?? string.Empty).TrimEnd();
                revisionDate = logItems[0].Time.ToLocalTime();
                if (string.IsNullOrWhiteSpace(author))
                {
                    author = logItems[0].Author;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to fetch SVN commit message for {config.Url}: {ex.Message}");
        }

        return new VcsCheckResult(revString, detail, commitMessage, author, RevisionDate: revisionDate);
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
