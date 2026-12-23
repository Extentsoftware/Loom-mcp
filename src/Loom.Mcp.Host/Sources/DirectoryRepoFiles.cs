using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Host.Sources;

/// <summary>A cloned working tree on disk. Nested repos are excluded so a parent folder does not absorb its children.</summary>
public sealed class DirectoryRepoFiles : IRepoFiles
{
    private const long MaxFileBytes = 1_000_000;

    private readonly string _root;
    private readonly Lazy<IReadOnlyList<string>> _paths;

    public DirectoryRepoFiles(string root, IReadOnlyCollection<string> excludedDirectories)
    {
        _root = root;
        _paths = new Lazy<IReadOnlyList<string>>(() => Enumerate(root, excludedDirectories));
    }

    public IReadOnlyList<string> Paths => _paths.Value;

    public string? ReadText(string path)
    {
        var full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            var info = new FileInfo(full);
            return info.Exists && info.Length <= MaxFileBytes ? File.ReadAllText(full) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<string> Enumerate(string root, IReadOnlyCollection<string> excluded)
    {
        var result = new List<string>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var entry in SafeEntries(directory))
            {
                var relative = Path.GetRelativePath(root, entry).Replace('\\', '/');
                if (RepoPathFilter.IsIgnored(relative) || excluded.Contains(entry, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (Directory.Exists(entry))
                {
                    pending.Push(entry);
                }
                else
                {
                    result.Add(relative);
                }
            }
        }

        return result;
    }

    private static List<string> SafeEntries(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).ToList();
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
    }
}
