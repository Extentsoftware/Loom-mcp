namespace Loom.Mcp.Core.Sources;

/// <summary>
/// The name a repo is catalogued under. It is the repo's own name, unless two sources both have that name: then each is
/// <c>name@source</c>.
/// </summary>
public static class RepoKey
{
    private const char Separator = '@';

    public static string Qualify(string name, string sourceId) => $"{name}{Separator}{sourceId}";

    /// <summary>The repo's own name, for rules that read names (prefixes, suffixes, matching a URL).</summary>
    public static string ShortName(string key)
    {
        var at = key.LastIndexOf(Separator);
        return at > 0 ? key[..at] : key;
    }

    /// <summary>The catalogue name of each handle, in the same order.</summary>
    public static IReadOnlyList<string> For(IReadOnlyList<RepoHandle> handles)
    {
        var shared = handles.GroupBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. handles.Select(h => shared.Contains(h.Name) && h.SourceId is not null ? Qualify(h.Name, h.SourceId) : h.Name)];
    }
}
