namespace Loom.Mcp.Core.Analysis;

/// <summary>Builds the map of linked systems and the people working on them.</summary>
public static class SystemMapBuilder
{
    public const int ShownSystems = 10;

    public static SystemMap Build(EstateData estate, IReadOnlyList<ActivityCommit> activity, DateTimeOffset now,
        PlatformNaming? naming = null, IReadOnlySet<string>? excluded = null)
    {
        // One caller configured in several settings files is still one link.
        var distinct = estate with { Links = [.. estate.Links.DistinctBy(l => (l.Repo, l.TargetRepo))] };
        var groups = SystemGrouper.Group(distinct, naming).Where(g => g.Name != SystemGrouper.Other).ToList();
        var links = groups
            .SelectMany(g => g.DependsOn
                .Where(e => e.ToSystem != SystemGrouper.Other && e.ToSystem != g.Name)
                .Select(e => (Pair: Pair(g.Name, e.ToSystem), Count: e.HttpLinks + e.BusChannels)))
            .GroupBy(l => l.Pair)
            .Select(g => new MapLink(g.Key.From, g.Key.To, g.Sum(l => l.Count)))
            .OrderByDescending(l => l.Count)
            .ThenBy(l => l.From, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.To, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var systemOf = groups.SelectMany(g => g.Repos.Select(r => (Repo: r, System: g.Name)))
            .ToDictionary(p => p.Repo, p => p.System, StringComparer.OrdinalIgnoreCase);
        var since = now.AddDays(-OverviewBuilder.BusyDays);
        var people = activity
            .Where(c => c.At >= since && c.Author.Length > 0 && systemOf.ContainsKey(c.Repo) && excluded?.Contains(c.Repo) != true)
            .GroupBy(c => c.Author, StringComparer.OrdinalIgnoreCase)
            .Select(g => new MapPerson(g.Key, [.. g.Select(c => systemOf[c.Repo]).Distinct().Order(StringComparer.OrdinalIgnoreCase)]))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var strength = groups.ToDictionary(g => g.Name, g => links.Where(l => l.From == g.Name || l.To == g.Name).Sum(l => l.Count));
        var team = groups.ToDictionary(g => g.Name, g => people.Count(p => p.Systems.Contains(g.Name)));
        // Systems people are working on come first, as the map is about who is working where.
        var shown = groups
            .OrderByDescending(g => team[g.Name] > 0)
            .ThenByDescending(g => team[g.Name] + strength[g.Name])
            .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Take(ShownSystems)
            .Select(g => g.Name)
            .ToList();
        var places = SystemLayout.Place(shown, links);

        return new SystemMap(
            [.. groups.Select(g =>
            {
                var (x, y, z) = places.GetValueOrDefault(g.Name);
                return new MapSystem(g.Name, g.Repos.Count, strength[g.Name], places.ContainsKey(g.Name), x, y, z);
            })],
            links,
            people);
    }

    private static (string From, string To) Pair(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
}
