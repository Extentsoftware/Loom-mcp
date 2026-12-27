namespace Loom.Mcp.Core.Analysis;

/// <summary>Picks out of the catalogue the things worth acting on. Lists are complete and ordered; the page decides how many to show.</summary>
public static class DashboardBuilder
{
    private const int SoleShare = 80;
    private const int SoleMinimumCommits = 10;

    /// <param name="unreadHistory">Repos whose commit history could not be read in full, which are never called quiet.</param>
    public static DashboardSummary Build(EstateData estate, IReadOnlySet<string> unreadHistory)
    {
        var channels = BusMapBuilder.Build(estate.BusRows);
        var majorBehind = PackageUsageBuilder.Build(estate.Packages).Where(p => p.Worst == VersionLag.Major).ToList();
        var people = estate.Contributors.GroupBy(c => c.Repo, StringComparer.OrdinalIgnoreCase).ToList();
        var active = people.Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // With no history anywhere (folders that are not git clones) every repo would look abandoned.
        var hasHistory = active.Count > 0;

        return new DashboardSummary(
            [.. channels.Where(c => c.Publishers.Count + c.ProbablePublishers.Count > 0 && c.Consumers.Count == 0 && c.ConfiguredOnly.Count == 0)],
            [.. channels.Where(c => c.Consumers.Count > 0 && c.Publishers.Count + c.ProbablePublishers.Count == 0)],
            Rank(estate.Links
                .Where(l => l.TargetRepo is not null && !l.TargetRepo.Equals(l.Repo, StringComparison.OrdinalIgnoreCase))
                .Select(l => (Name: l.TargetRepo!, By: l.Repo))),
            Rank(estate.DbUses
                .Where(d => d.ObjectType == "table" && !d.ObjectName.StartsWith('('))
                .Select(d => (Name: d.ObjectName, By: d.Repo)))
                .Where(t => t.Count > 1).ToList(),
            majorBehind,
            Rank(majorBehind.SelectMany(p => p.Uses.Where(u => u.Lag == VersionLag.Major).Select(u => (Name: u.Repo, By: $"{p.Ecosystem}:{p.Name}")))),
            [.. people.Select(g => Sole(g.Key, [.. g.Select(c => c.Contributor)]))
                .OfType<SolePerson>()
                .OrderByDescending(s => s.Total)
                .ThenBy(s => s.Repo, StringComparer.OrdinalIgnoreCase)],
            hasHistory ? [.. estate.Repos.Where(r => !active.Contains(r) && !unreadHistory.Contains(r)).Order(StringComparer.OrdinalIgnoreCase)] : [],
            hasHistory);
    }

    // How many different things point at each name.
    private static IReadOnlyList<RankedItem> Rank(IEnumerable<(string Name, string By)> pairs) =>
        [.. pairs.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new RankedItem(g.Key, g.Select(p => p.By).Distinct(StringComparer.OrdinalIgnoreCase).Count()))
            .OrderByDescending(i => i.Count)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)];

    private static SolePerson? Sole(string repo, IReadOnlyList<Model.ContributorFact> contributors)
    {
        var total = contributors.Sum(c => c.Commits);
        var top = contributors.OrderByDescending(c => c.Commits).First();
        return total >= SoleMinimumCommits && top.Commits * 100 >= total * SoleShare ? new SolePerson(repo, top.Name, top.Commits, total) : null;
    }
}
