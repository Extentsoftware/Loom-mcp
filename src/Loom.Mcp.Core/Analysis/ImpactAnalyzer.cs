namespace Loom.Mcp.Core.Analysis;

/// <summary>Answers "what do I need to check if I change this?" for a repo, table, topic, message type or endpoint route.</summary>
public static class ImpactAnalyzer
{
    public static readonly string[] Kinds = ["repo", "table", "topic", "message", "endpoint"];

    private const string StaticNote = "Built by static analysis: a repo that reaches this some other way (a shared library, runtime-built URLs) will not appear.";

    public static ImpactResult Analyze(EstateData data, string kind, string name) => kind.ToLowerInvariant() switch
    {
        "repo" => ForRepo(data, name),
        "table" => ForTable(data, name),
        "topic" => ForChannel(data, name, topic: true),
        "message" => ForChannel(data, name, topic: false),
        "endpoint" => ForEndpoint(data, name),
        _ => new ImpactResult(kind, name, [], [], [], [$"Unknown kind '{kind}'. Use one of: {string.Join(", ", Kinds)}."]),
    };

    private static ImpactResult ForRepo(EstateData data, string name)
    {
        var repo = data.Repos.FirstOrDefault(r => r.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (repo is null)
        {
            return new ImpactResult("repo", name, [], [], [], [$"No repo named '{name}'."]);
        }

        var direct = new List<ImpactItem>();
        foreach (var link in data.Links.Where(l => string.Equals(l.TargetRepo, repo, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Repo))
        {
            direct.Add(new ImpactItem(link.Repo, "calls it over HTTP", link.ConfigKey));
        }

        foreach (var channel in BusMapBuilder.Build(data.BusRows).Where(c => c.Publishers.Concat(c.ProbablePublishers).Any(p => p.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))))
        {
            var label = string.Join(" / ", channel.Topics.Concat(channel.MessageTypes).Take(2));
            direct.AddRange(channel.Consumers.Where(c => !c.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))
                .Select(c => new ImpactItem(c.Repo, "consumes a message it publishes", label)));
        }

        var written = data.DbUses.Where(d => d.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && d.Operation is "write" or "exec" && d.ObjectType != "database" && !d.ObjectName.StartsWith('(')).Select(d => d.ObjectName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        direct.AddRange(data.DbUses.Where(d => written.Contains(d.ObjectName) && !d.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)).DistinctBy(d => (d.Repo, d.ObjectName))
            .Select(d => new ImpactItem(d.Repo, $"{d.Operation}s a table/procedure it writes", d.ObjectName)));

        var directRepos = direct.Select(d => d.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var indirect = data.Links.Where(l => l.TargetRepo is not null && directRepos.Contains(l.TargetRepo) && !directRepos.Contains(l.Repo) && !l.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(l => l.Repo).Select(l => new ImpactItem(l.Repo, "calls " + l.TargetRepo, l.ConfigKey)).ToList();
        return new ImpactResult("repo", repo, [repo], Dedupe(direct), indirect, [StaticNote]);
    }

    private static ImpactResult ForTable(EstateData data, string name)
    {
        var uses = data.DbUses.Where(d => d.ObjectType != "database" && !d.ObjectName.StartsWith('(')
            && (d.ObjectName.Equals(name, StringComparison.OrdinalIgnoreCase) || d.ObjectName.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))).ToList();
        if (uses.Count == 0)
        {
            uses = [.. data.DbUses.Where(d => d.ObjectType != "database" && d.ObjectName.Contains(name, StringComparison.OrdinalIgnoreCase))];
        }

        var items = uses.DistinctBy(d => (d.Repo, d.ObjectName, d.Operation))
            .OrderBy(d => d.Operation == "owns" ? 0 : d.Operation is "write" or "exec" ? 1 : 2).ThenBy(d => d.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(d => new ImpactItem(d.Repo, d.Operation switch { "owns" => "owns the schema (creates or migrates it)", "write" => "writes it", "exec" => "executes it", _ => "reads it" }, d.ObjectName)).ToList();
        var notes = new List<string> { "Change the schema and every reader and writer here is affected; changing only the data mostly affects readers.", StaticNote };
        return new ImpactResult("table", name, [.. uses.Select(u => u.ObjectName).Distinct(StringComparer.OrdinalIgnoreCase)], items, [], notes);
    }

    private static ImpactResult ForChannel(EstateData data, string name, bool topic)
    {
        var groups = BusMapBuilder.Build(data.BusRows)
            .Where(g => (topic ? g.Topics : g.MessageTypes).Any(t => t.Contains(name, StringComparison.OrdinalIgnoreCase))).ToList();
        var items = new List<ImpactItem>();
        foreach (var g in groups)
        {
            var label = string.Join(" / ", g.Topics.Concat(g.MessageTypes).Take(2));
            items.AddRange(g.Publishers.Select(p => new ImpactItem(p.Repo, "publishes it", label)));
            items.AddRange(g.ProbablePublishers.Select(p => new ImpactItem(p.Repo, "probably publishes it (config only)", label)));
            items.AddRange(g.Consumers.Select(p => new ImpactItem(p.Repo, "consumes it" + (p.Subscription is null ? string.Empty : $" via {p.Subscription}"), label)));
            items.AddRange(g.ConfiguredOnly.Select(p => new ImpactItem(p.Repo, "is configured for it", label)));
        }

        var notes = new List<string> { "Adding fields is usually safe for consumers; renaming or removing fields breaks them.", StaticNote };
        return new ImpactResult(topic ? "topic" : "message", name, [.. groups.SelectMany(g => topic ? g.Topics : g.MessageTypes).Distinct(StringComparer.OrdinalIgnoreCase)], Dedupe(items), [], notes);
    }

    private static ImpactResult ForEndpoint(EstateData data, string text)
    {
        var endpoints = data.Endpoints.Where(e => e.Route.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        var direct = endpoints.Select(e => new ImpactItem(e.Repo, $"exposes {e.Method} {e.Route}", e.Visibility)).DistinctBy(i => (i.Repo, i.Relationship)).ToList();
        var owners = endpoints.Select(e => e.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var indirect = data.Links.Where(l => l.TargetRepo is not null && owners.Contains(l.TargetRepo)).DistinctBy(l => (l.Repo, l.TargetRepo))
            .Select(l => new ImpactItem(l.Repo, $"calls {l.TargetRepo} (may use this route)", l.ConfigKey)).ToList();
        var notes = new List<string> { "A caller is linked to the repo, not to a single route, so the callers listed may not use this endpoint.", StaticNote };
        return new ImpactResult("endpoint", text, [.. endpoints.Select(e => e.Route).Distinct(StringComparer.OrdinalIgnoreCase).Take(20)], direct, indirect, notes);
    }

    private static List<ImpactItem> Dedupe(IEnumerable<ImpactItem> items) => [.. items.DistinctBy(i => (i.Repo, i.Relationship, i.Detail))];
}
