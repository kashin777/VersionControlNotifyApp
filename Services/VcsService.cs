using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using LibGit2Sharp;
using SharpSvn;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public record VcsCheckResult(string LatestRevision, string? DetailMessage = null);

public class VcsService
{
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

    private static VcsCheckResult GetGitLatestRevision(RepositoryConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        IEnumerable<Reference> references;
        if (!string.IsNullOrWhiteSpace(config.Username))
        {
            references = Repository.ListRemoteReferences(
                config.Url,
                (_url, _usernameFromUrl, _types) => new UsernamePasswordCredentials
                {
                    Username = config.Username,
                    Password = config.Password ?? string.Empty
                });
        }
        else
        {
            references = Repository.ListRemoteReferences(config.Url);
        }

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

    private static VcsCheckResult GetSvnLatestRevision(RepositoryConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException("Repository URL is empty.");
        }

        using var client = new SvnClient();

        if (!string.IsNullOrWhiteSpace(config.Username))
        {
            client.Authentication.Clear();
            client.Authentication.DefaultCredentials = new NetworkCredential(
                config.Username,
                config.Password ?? string.Empty);
        }

        var target = SvnTarget.FromString(config.Url);
        client.GetInfo(target, out SvnInfoEventArgs info);

        long latestRev = info.LastChangeRevision > 0 ? info.LastChangeRevision : info.Revision;
        string? detail = !string.IsNullOrWhiteSpace(info.LastChangeAuthor)
            ? $"r{latestRev} by {info.LastChangeAuthor}"
            : $"r{latestRev}";

        return new VcsCheckResult(latestRev.ToString(), detail);
    }
}
