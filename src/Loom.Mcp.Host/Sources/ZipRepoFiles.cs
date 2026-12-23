using System.IO.Compression;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Host.Sources;

/// <summary>A repo downloaded as a zip. Entries are read on demand and only the useful ones are listed.</summary>
public sealed class ZipRepoFiles : IRepoFiles, IDisposable
{
    private const long MaxFileBytes = 1_000_000;

    private readonly ZipArchive _archive;
    private readonly Dictionary<string, ZipArchiveEntry> _entries;

    /// <param name="archive">The downloaded zip.</param>
    /// <param name="stripSingleRoot">GitHub wraps every file in one folder (owner-repo-sha/). Set this to drop it so paths start at the repo root.</param>
    public ZipRepoFiles(ZipArchive archive, bool stripSingleRoot = false)
    {
        _archive = archive;
        _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var root = stripSingleRoot ? SingleRoot(archive) : string.Empty;
        foreach (var entry in archive.Entries.Where(e => e.Length > 0 && e.Length <= MaxFileBytes))
        {
            _entries.TryAdd(entry.FullName.TrimStart('/')[root.Length..], entry);
        }

        Paths = [.. _entries.Keys.Where(p => !RepoPathFilter.IsIgnored(p))];
    }

    public IReadOnlyList<string> Paths { get; }

    // "dir/" when every entry sits under one top-level folder, otherwise empty.
    private static string SingleRoot(ZipArchive archive)
    {
        var first = archive.Entries.Select(e => e.FullName.TrimStart('/')).FirstOrDefault(n => n.Contains('/', StringComparison.Ordinal));
        if (first is null)
        {
            return string.Empty;
        }

        var root = first[..(first.IndexOf('/', StringComparison.Ordinal) + 1)];
        return archive.Entries.All(e => e.FullName.TrimStart('/').StartsWith(root, StringComparison.Ordinal)) ? root : string.Empty;
    }

    public void Dispose() => _archive.Dispose();

    public string? ReadText(string path)
    {
        if (!_entries.TryGetValue(path, out var entry))
        {
            return null;
        }

        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
