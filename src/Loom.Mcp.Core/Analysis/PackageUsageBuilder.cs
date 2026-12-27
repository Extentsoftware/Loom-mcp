namespace Loom.Mcp.Core.Analysis;

/// <summary>Turns the per-repo package facts into one row per package, comparing each repo with the newest version in use.</summary>
public static class PackageUsageBuilder
{
    public static IReadOnlyList<PackageSummary> Build(IReadOnlyList<EstatePackage> packages) =>
        [.. packages.GroupBy(p => (p.Ecosystem, Name: p.Name.ToUpperInvariant()))
            .Select(g => Summarise(g.Key.Ecosystem, [.. g]))
            .Where(s => s.Uses.Count > 0)
            .OrderByDescending(s => s.Uses.Count)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Ecosystem, StringComparer.Ordinal)];

    private static PackageSummary Summarise(string ecosystem, List<EstatePackage> rows)
    {
        var uses = rows.Where(r => r.Direction == PackageLinkResolver.Uses).ToList();
        var versions = uses.Select(u => (Text: u.Version, Parsed: DeclaredVersion.Parse(u.Version)))
            .Where(v => v.Parsed is { Wildcard: false })
            .ToList();
        // A pre-release one repo is trying out does not put everyone on the released version behind.
        var released = versions.Where(v => !v.Parsed!.IsPrerelease).ToList();
        var newest = (released.Count > 0 ? released : versions)
            .OrderByDescending(v => v.Parsed!, Comparer<DeclaredVersion>.Create((a, b) => a.CompareTo(b)))
            .FirstOrDefault();

        return new PackageSummary(
            ecosystem,
            rows[0].Name,
            newest.Text,
            [.. rows.Where(r => r.Direction != PackageLinkResolver.Uses).Select(r => r.Repo).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            [.. uses.GroupBy(u => u.Repo, StringComparer.OrdinalIgnoreCase)
                .Select(g => Use(g.Key, g.Select(u => u.Version).OfType<string>(), newest.Parsed))
                .OrderByDescending(u => u.Lag)
                .ThenBy(u => u.Repo, StringComparer.OrdinalIgnoreCase)]);
    }

    private static PackageRepoUse Use(string repo, IEnumerable<string> declared, DeclaredVersion? newest)
    {
        var versions = declared.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var lag = newest is null
            ? VersionLag.Unknown
            : versions.Select(DeclaredVersion.Parse).OfType<DeclaredVersion>().Select(v => v.Behind(newest)).DefaultIfEmpty(VersionLag.Unknown).Max();
        return new PackageRepoUse(repo, versions, lag);
    }
}
