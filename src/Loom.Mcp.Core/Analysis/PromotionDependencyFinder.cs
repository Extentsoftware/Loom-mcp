namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Finds what a repo needs in place first: services it calls, publishers of messages it consumes, and the db-* repos
/// that own tables it uses. All of it is static analysis, so it is a strong hint and not a guarantee.
/// </summary>
public static class PromotionDependencyFinder
{
    public static IReadOnlyList<PromotionDependency> Find(EstateData data, string repo)
    {
        var found = new List<PromotionDependency>();
        bool Self(string other) => other.Equals(repo, StringComparison.OrdinalIgnoreCase);

        foreach (var link in data.Links.Where(l => Self(l.Repo) && l.TargetRepo is not null && !Self(l.TargetRepo)).DistinctBy(l => l.TargetRepo))
        {
            found.Add(new PromotionDependency(link.TargetRepo!, $"it calls it over HTTP ({link.ConfigKey})", false));
        }

        foreach (var channel in BusMapBuilder.Build(data.BusRows).Where(c => c.Consumers.Any(p => Self(p.Repo))))
        {
            var label = string.Join(" / ", channel.Topics.Concat(channel.MessageTypes).Take(2));
            found.AddRange(channel.Publishers.Where(p => !Self(p.Repo)).Select(p => new PromotionDependency(p.Repo, $"it publishes {label}, which this repo consumes", false)));
            found.AddRange(channel.ProbablePublishers.Where(p => !Self(p.Repo)).Select(p => new PromotionDependency(p.Repo, $"it probably publishes {label}, which this repo consumes", true)));
        }

        var used = data.DbUses.Where(d => Self(d.Repo) && d.ObjectType != "database" && d.Operation != "owns" && !d.ObjectName.StartsWith('(')).Select(d => d.ObjectName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var owner in data.DbUses.Where(d => d.Operation == "owns" && !Self(d.Repo) && used.Contains(d.ObjectName)).DistinctBy(d => (d.Repo, d.ObjectName)))
        {
            found.Add(new PromotionDependency(owner.Repo, $"it owns the schema of {owner.ObjectName}, which this repo uses", false));
        }

        return [.. found.GroupBy(f => f.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PromotionDependency(g.Key, string.Join("; ", g.Select(x => x.Reason).Distinct()), g.All(x => x.Probable)))
            .OrderBy(d => d.Repo, StringComparer.OrdinalIgnoreCase)];
    }
}
