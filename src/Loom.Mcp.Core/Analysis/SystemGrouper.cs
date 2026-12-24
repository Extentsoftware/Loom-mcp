namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Groups repos into systems by the first word of the repo name (a probable grouping, not a proven one), and
/// counts the HTTP links and Service Bus channels between systems.
/// </summary>
public static class SystemGrouper
{
    public const string Other = "(ungrouped)";

    private static readonly string[] GluedSuffixes = ["appui", "api", "ui", "bff", "worker"];

    public static string SystemOf(string repo, PlatformNaming? naming = null)
    {
        var name = Sources.RepoKey.ShortName(repo).ToLowerInvariant();
        if (name.StartsWith("db-", StringComparison.Ordinal))
        {
            name = name[3..];
        }

        foreach (var prefix in (naming ?? PlatformNaming.None).Prefixes)
        {
            if (name.StartsWith(prefix + "-", StringComparison.Ordinal))
            {
                name = name[(prefix.Length + 1)..];
                break;
            }

            if (name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length + 3)
            {
                name = name[prefix.Length..];
                break;
            }
        }

        var word = name.Split('-', '_', '.')[0];
        foreach (var suffix in GluedSuffixes.Where(s => word.Length - s.Length >= 4 && word.EndsWith(s, StringComparison.Ordinal)))
        {
            word = word[..^suffix.Length];
            break;
        }

        return word.EndsWith("ies", StringComparison.Ordinal) ? word[..^3] + "y" : word;
    }

    public static IReadOnlyList<SystemGroup> Group(EstateData data, PlatformNaming? naming = null)
    {
        string SystemOf(string repo) => SystemGrouper.SystemOf(repo, naming);
        var bySystem = data.Repos.GroupBy(SystemOf, StringComparer.OrdinalIgnoreCase).ToList();
        var multi = bySystem.Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Of(string repo) => multi.Contains(SystemOf(repo)) ? SystemOf(repo) : Other;

        var http = data.Links.Where(l => l.TargetRepo is not null && Of(l.Repo) != Of(l.TargetRepo))
            .GroupBy(l => (From: Of(l.Repo), To: Of(l.TargetRepo!))).ToDictionary(g => g.Key, g => g.Count());
        var bus = new Dictionary<(string From, string To), int>();
        foreach (var channel in BusMapBuilder.Build(data.BusRows))
        {
            var publishers = channel.Publishers.Concat(channel.ProbablePublishers).Select(p => Of(p.Repo)).Distinct();
            var consumers = channel.Consumers.Select(p => Of(p.Repo)).Distinct().ToList();
            foreach (var from in publishers)
            {
                foreach (var to in consumers.Where(c => c != from))
                {
                    bus[(from, to)] = bus.GetValueOrDefault((from, to)) + 1;
                }
            }
        }

        var groups = bySystem.Where(g => multi.Contains(g.Key)).Select(g => (Name: g.Key, Repos: g.Order(StringComparer.OrdinalIgnoreCase).ToList())).ToList();
        var others = bySystem.Where(g => !multi.Contains(g.Key)).SelectMany(g => g).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (others.Count > 0)
        {
            groups.Add((Other, others));
        }

        return [.. groups.OrderByDescending(g => g.Name != Other).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(g => new SystemGroup(
            g.Name,
            g.Repos,
            [.. http.Keys.Where(k => k.From == g.Name).Concat(bus.Keys.Where(k => k.From == g.Name)).Select(k => k.To).Distinct()
                .Select(to => new SystemEdge(to, http.GetValueOrDefault((g.Name, to)), bus.GetValueOrDefault((g.Name, to))))
                .OrderBy(e => e.ToSystem, StringComparer.OrdinalIgnoreCase)]))];
    }
}
