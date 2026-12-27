namespace Loom.Mcp.Core.Analysis;

/// <summary>One package across the catalogue. Newest is the highest version any repo declares, not the latest released.</summary>
public sealed record PackageSummary(string Ecosystem, string Name, string? Newest, IReadOnlyList<string> BuiltBy, IReadOnlyList<PackageRepoUse> Uses)
{
    public int Behind => Uses.Count(u => u.Lag > VersionLag.Current);

    public VersionLag Worst => Uses.Count == 0 ? VersionLag.Unknown : Uses.Max(u => u.Lag);
}
