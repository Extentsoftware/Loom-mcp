using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Finds cloned git repos under a root folder. Used for local development, where every repo is already on disk.</summary>
public sealed class LocalFolderRepoSource(IOptions<CatalogueOptions> options) : IRepoSource
{
    private const int MaxDepth = 3;

    private static readonly string[] SkippedFolders = ["worktrees", "_review", "node_modules", "bin", "obj"];

    private readonly string _root = options.Value.LocalRoot;

    public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken)
    {
        var repoDirectories = new List<string>();
        Discover(_root, 0, repoDirectories);

        var handles = repoDirectories
            .GroupBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(d => d.Length).First())
            .Select(d => ToHandle(d, repoDirectories))
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Task.FromResult<IReadOnlyList<RepoHandle>>(handles);
    }

    private static void Discover(string directory, int depth, List<string> repos)
    {
        if (Directory.Exists(Path.Combine(directory, ".git")) || File.Exists(Path.Combine(directory, ".git")))
        {
            repos.Add(directory);
        }

        if (depth >= MaxDepth)
        {
            return;
        }

        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            var name = Path.GetFileName(child);
            if (!name.StartsWith('.') && !SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                Discover(child, depth + 1, repos);
            }
        }
    }

    private static RepoHandle ToHandle(string directory, List<string> allRepos)
    {
        var nested = allRepos.Where(r => r.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList();
        return new RepoHandle(
            Path.GetFileName(directory),
            GitMetadata.RemoteUrl(directory),
            GitMetadata.Branch(directory),
            _ => Task.FromResult<IRepoFiles>(new DirectoryRepoFiles(directory, nested)))
        {
            History = (since, ct) => LocalCommitLog.ReadAsync(directory, since, ct),
        };
    }
}
