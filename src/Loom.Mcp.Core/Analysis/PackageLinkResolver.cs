namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Joins the repos that build a package to the repos that use it. A declared publisher beats a probable one, and a
/// package that more than one repo builds with equal proof is left unlinked rather than guessed.
/// </summary>
public static class PackageLinkResolver
{
    public const string Publishes = "publishes";
    public const string ProbablyPublishes = "probably publishes";
    public const string Uses = "uses";

    public static IReadOnlyList<PackageLink> Resolve(IReadOnlyList<EstatePackage> packages)
    {
        var publishers = Publishers(packages).Where(p => p.Value.Repos.Count == 1)
            .ToDictionary(p => p.Key, p => (Repo: p.Value.Repos[0], p.Value.Probable));
        var links = new List<PackageLink>();
        foreach (var use in packages.Where(p => p.Direction == Uses))
        {
            if (publishers.TryGetValue(Key(use), out var publisher) && !publisher.Repo.Equals(use.Repo, StringComparison.OrdinalIgnoreCase))
            {
                links.Add(new PackageLink(publisher.Repo, use.Repo, use.Name, use.Version, publisher.Probable, use.Ecosystem));
            }
        }

        return [.. links.DistinctBy(l => (l.Publisher, l.Consumer, l.Ecosystem, l.Package.ToUpperInvariant()))];
    }

    /// <summary>Packages that several repos build with equal proof, which therefore link nothing.</summary>
    public static IReadOnlyList<(string Package, IReadOnlyList<string> Repos)> Ambiguous(IReadOnlyList<EstatePackage> packages) =>
        [.. Publishers(packages).Where(p => p.Value.Repos.Count > 1).Select(p => (p.Value.Name, (IReadOnlyList<string>)p.Value.Repos))];

    private static (string Ecosystem, string Name) Key(EstatePackage package) => (package.Ecosystem, package.Name.ToUpperInvariant());

    private static Dictionary<(string Ecosystem, string Name), (string Name, List<string> Repos, bool Probable)> Publishers(IReadOnlyList<EstatePackage> packages) =>
        packages.Where(p => p.Direction is Publishes or ProbablyPublishes)
            .GroupBy(Key)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var declared = g.Any(p => p.Direction == Publishes);
                    var repos = g.Where(p => !declared || p.Direction == Publishes).Select(p => p.Repo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    return (g.First().Name, repos, !declared);
                });
}
