using System.Text.RegularExpressions;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Makes one entry of a repo that several sources offer, such as a GitHub repo that is also cloned on disk. Two entries are the
/// same repo when their remote addresses are; a folder name alone is not enough, so a clone with no remote stays separate.
/// </summary>
public static partial class DuplicateRepos
{
    /// <summary>
    /// The entry that survives is the hosted one, with its name, address and source. When <paramref name="useLocalBranches"/> is
    /// set and a clone is on a branch other than the hosted default, its files and branch are read in place of the hosted ones.
    /// </summary>
    public static IReadOnlyList<RepoHandle> Merge(IReadOnlyList<RepoHandle> handles, bool useLocalBranches)
    {
        var same = handles.Select((h, i) => (Handle: h, Key: Identity(h.Url) ?? $"#{i}"))
            .GroupBy(x => x.Key, x => x.Handle, StringComparer.Ordinal);
        return [.. same.Select(g => Pick([.. g], useLocalBranches))];
    }

    private static RepoHandle Pick(List<RepoHandle> copies, bool useLocalBranches)
    {
        var hosted = copies.FirstOrDefault(h => !h.OnDisk);
        if (hosted is null)
        {
            return copies[0];
        }

        // A detached clone is on no branch, so there is nothing of its own to prefer.
        var branched = useLocalBranches && hosted.Branch is not null
            ? copies.FirstOrDefault(h => h.OnDisk && h.Branch is not null && !h.Branch.Equals(hosted.Branch, StringComparison.Ordinal))
            : null;
        return branched is null ? hosted : hosted with { Branch = branched.Branch, Open = branched.Open, OnDisk = true };
    }

    /// <summary>One spelling for the ways a remote can be written (https, ssh, old Azure DevOps hosts). Null when it is not one.</summary>
    internal static string? Identity(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        string host, path;
        var scp = ScpRegex().Match(url);
        if (scp.Success)
        {
            (host, path) = (scp.Groups["host"].Value, scp.Groups["path"].Value);
        }
        else if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "ssh" or "git")
        {
            (host, path) = (uri.Host, uri.AbsolutePath);
        }
        else
        {
            return null;
        }

        host = host.ToUpperInvariant();
        var parts = Uri.UnescapeDataString(path).ToUpperInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count == 0)
        {
            return null;
        }

        if (parts[^1].EndsWith(".GIT", StringComparison.Ordinal))
        {
            parts[^1] = parts[^1][..^4];
        }

        if (host == "SSH.GITHUB.COM")
        {
            host = "GITHUB.COM";
        }
        else if (host is "SSH.DEV.AZURE.COM" or "VS-SSH.VISUALSTUDIO.COM" && parts[0] == "V3")
        {
            host = "DEV.AZURE.COM";
            parts.RemoveAt(0);
        }
        else if (host.EndsWith(".VISUALSTUDIO.COM", StringComparison.Ordinal))
        {
            parts.Remove("DEFAULTCOLLECTION");
            parts.Insert(0, host[..host.IndexOf('.', StringComparison.Ordinal)]);
            host = "DEV.AZURE.COM";
        }

        if (host == "DEV.AZURE.COM")
        {
            var git = parts.IndexOf("_GIT");
            if (git == 1 && parts.Count == 3)
            {
                // A repo named after its project is addressed without the project.
                parts[1] = parts[2];
            }
            else if (git >= 0)
            {
                parts.RemoveAt(git);
            }
        }

        return $"{host}/{string.Join('/', parts)}";
    }

    // git@host:owner/name. The host has two characters or more, so a Windows drive letter is not taken for one.
    [GeneratedRegex(@"^(?:[^@/\\]+@)?(?<host>[^/\\:@]{2,}):(?!//)(?<path>.+)$")]
    private static partial Regex ScpRegex();
}
