using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Answers "what do I need to check if I change this?" for a repo, table, topic, message type or endpoint route.</summary>
public static class ImpactAnalyzer
{
    public static readonly string[] Kinds = ["repo", "table", "topic", "message", "endpoint", "package"];

    private const string StaticNote = "Built by static analysis: a repo that reaches this some other way (source copied in, runtime-built URLs) will not appear.";

    public static ImpactResult Analyze(EstateData data, string kind, string name)
    {
        var result = Find(data, kind, name);
        var direct = PeopleAndTests.Annotate(data, result.Direct);
        var indirect = PeopleAndTests.Annotate(data, result.Indirect);
        return result with { Direct = direct, Indirect = indirect, Notes = [.. result.Notes, .. PeopleAndTests.Notes([.. direct, .. indirect])] };
    }

    private static ImpactResult Find(EstateData data, string kind, string name) => kind.ToLowerInvariant() switch
    {
        "repo" => ForRepo(data, name),
        "table" => ForTable(data, name),
        "topic" => ForChannel(data, name, topic: true),
        "message" => ForChannel(data, name, topic: false),
        "endpoint" => ForEndpoint(data, name),
        "package" => ForPackage(data, name),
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
        foreach (var link in BestFirst(data.Links.Where(l => string.Equals(l.TargetRepo, repo, StringComparison.OrdinalIgnoreCase))).DistinctBy(l => l.Repo))
        {
            direct.Add(Http(link, "calls it over HTTP"));
        }

        foreach (var channel in BusMapBuilder.Build(data.BusRows).Where(c => c.Publishers.Concat(c.ProbablePublishers).Any(p => p.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))))
        {
            var label = string.Join(" / ", channel.Topics.Concat(channel.MessageTypes).Take(2));
            var proven = channel.Publishers.Any(p => p.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && LinkResolution.ConfidenceOfFile(p.Evidence) == LinkResolution.Certain);
            direct.AddRange(channel.Consumers.Where(c => !c.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))
                .Select(c => Bus(c, "consumes a message it publishes", label))
                .Select(i => proven ? i : i with { Confidence = LinkResolution.Probable }));
        }

        var written = data.DbUses.Where(d => d.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && d.Operation is "write" or "exec" && d.ObjectType != "database" && !d.ObjectName.StartsWith('(')).Select(d => d.ObjectName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        direct.AddRange(data.DbUses.Where(d => written.Contains(d.ObjectName) && !d.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)).DistinctBy(d => (d.Repo, d.ObjectName))
            .Select(d => new ImpactItem(d.Repo, $"{d.Operation}s a table/procedure it writes", d.ObjectName, LinkResolution.Probable, d.SourceFile)));

        var packageLinks = PackageLinkResolver.Resolve(data.Packages);
        direct.AddRange(packageLinks.Where(l => l.Publisher.Equals(repo, StringComparison.OrdinalIgnoreCase))
            .Select(l => new ImpactItem(l.Consumer, l.Probable ? $"uses {Ecosystems.WithArticle(l.Ecosystem)} package it probably builds" : $"uses {Ecosystems.WithArticle(l.Ecosystem)} package it builds", Label(l.Package, l.Version))));

        var directRepos = direct.Select(d => d.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var indirect = BestFirst(data.Links.Where(l => l.TargetRepo is not null && directRepos.Contains(l.TargetRepo) && !directRepos.Contains(l.Repo) && !l.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(l => l.Repo).Select(l => Http(l, "calls " + l.TargetRepo)).ToList();
        indirect.AddRange(Downstream(packageLinks, repo, directRepos));
        var notes = PackageLinkResolver.Ambiguous(data.Packages).Where(a => a.Repos.Contains(repo, StringComparer.OrdinalIgnoreCase))
            .Select(a => $"{a.Package} is built by several repos ({string.Join(", ", a.Repos)}), so its users are not listed.");
        var rivals = data.Links.Where(l => l.TargetRepo is null && l.Candidates is not null && l.Candidates.Split(", ").Contains(repo, StringComparer.OrdinalIgnoreCase))
            .Select(l => $"{l.Repo} may call it: {l.ConfigKey} at {LinkResolution.Evidence(l.SourceFile, l.Line, null)} fits several repos ({l.Candidates}).")
            .Distinct().ToList();
        return new ImpactResult("repo", repo, [repo], Dedupe(direct), indirect, [.. notes, .. Capped(rivals), StaticNote]);
    }

    // A repo that uses the package and builds its own passes the change on, so follow those until nothing new is reached.
    private static IEnumerable<ImpactItem> Downstream(IReadOnlyList<PackageLink> links, string start, HashSet<string> direct)
    {
        // A repo already listed as directly affected is still followed: the users of its packages are affected too.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };
        var frontier = new Queue<string>(links.Where(l => l.Publisher.Equals(start, StringComparison.OrdinalIgnoreCase)).Select(l => l.Consumer));
        while (frontier.Count > 0)
        {
            var publisher = frontier.Dequeue();
            foreach (var link in links.Where(l => l.Publisher.Equals(publisher, StringComparison.OrdinalIgnoreCase)))
            {
                if (seen.Add(link.Consumer))
                {
                    frontier.Enqueue(link.Consumer);
                    if (!direct.Contains(link.Consumer))
                    {
                        yield return new ImpactItem(link.Consumer, $"uses {Ecosystems.WithArticle(link.Ecosystem)} package built by {link.Publisher}", Label(link.Package, link.Version));
                    }
                }
            }
        }
    }

    private static ImpactResult ForPackage(EstateData data, string name)
    {
        var matches = data.Packages.Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0)
        {
            matches = [.. data.Packages.Where(p => p.Name.Contains(name, StringComparison.OrdinalIgnoreCase))];
        }

        var items = matches.OrderBy(p => p.Direction == PackageLinkResolver.Uses ? 1 : 0).ThenBy(p => p.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(p => new ImpactItem(p.Repo, p.Direction switch { PackageLinkResolver.Publishes => "builds it", PackageLinkResolver.ProbablyPublishes => "probably builds it", _ => "uses it" }, Label(p.Name, p.Version)));
        return new ImpactResult("package", name, [.. matches.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase)], Dedupe(items), [], ["A repo on an older version is only affected once it upgrades.", StaticNote]);
    }

    private static string Label(string package, string? version) => version is null ? package : $"{package} {version}";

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
            .Select(d => new ImpactItem(d.Repo, d.Operation switch { "owns" => "owns the schema (creates or migrates it)", "write" => "writes it", "exec" => "executes it", _ => "reads it" }, d.ObjectName,
                LinkResolution.ConfidenceOfFile(d.SourceFile), d.SourceFile)).ToList();
        var notes = new List<string> { "Change the schema and every reader and writer here is affected; changing only the data mostly affects readers.", StaticNote };
        return new ImpactResult("table", name, [.. uses.Select(u => u.ObjectName).Distinct(StringComparer.OrdinalIgnoreCase)], items, [], notes);
    }

    private static ImpactResult ForChannel(EstateData data, string name, bool topic)
    {
        var channels = BusMapBuilder.Build(data.BusRows);
        List<BusMapGroup> Named(string text) =>
            [.. channels.Where(g => (topic ? g.Topics : g.MessageTypes).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase)))];
        var groups = Named(name);
        if (groups.Count == 0 && !topic)
        {
            // A channel shows a type by its short name unless two namespaces share it.
            groups = Named(MessageTypeName.WithoutNamespace(name));
        }
        var items = new List<ImpactItem>();
        foreach (var g in groups)
        {
            var label = string.Join(" / ", g.Topics.Concat(g.MessageTypes).Take(2));
            items.AddRange(g.Publishers.Select(p => Bus(p, "publishes it", label)));
            items.AddRange(g.ProbablePublishers.Select(p => Bus(p, "probably publishes it (config only)", label) with { Confidence = LinkResolution.Probable }));
            items.AddRange(g.Consumers.Select(p => Bus(p, "consumes it" + (p.Subscription is null ? string.Empty : $" via {p.Subscription}"), label)));
            items.AddRange(g.ConfiguredOnly.Select(p => Bus(p, "is configured for it", label) with { Confidence = LinkResolution.Probable }));
        }

        var notes = new List<string> { "Adding fields is usually safe for consumers; renaming or removing fields breaks them.", StaticNote };
        var types = groups.SelectMany(g => g.MessageTypes).Select(MessageTypeName.WithoutNamespace).Distinct(StringComparer.Ordinal);
        notes.AddRange(Capped([.. types.SelectMany(t => ContractAnalyzer.Analyze(data, t).Where(c => c.Name == t)).SelectMany(c => c.Differences).Select(d => "Contract: " + d)]));
        return new ImpactResult(topic ? "topic" : "message", name, [.. groups.SelectMany(g => topic ? g.Topics : g.MessageTypes).Distinct(StringComparer.OrdinalIgnoreCase)], Dedupe(items), [], notes);
    }

    private static ImpactResult ForEndpoint(EstateData data, string text)
    {
        var endpoints = data.Endpoints.Where(e => e.Route.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        var direct = endpoints.Select(e => new ImpactItem(e.Repo, $"exposes {e.Method} {e.Route}", e.Visibility)).DistinctBy(i => (i.Repo, i.Relationship)).ToList();
        var owners = endpoints.Select(e => e.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var called = data.ClientCalls.Where(c => c.Call.TargetRoute is not null && endpoints.Any(e => Serves(e, c.Call))).ToList();
        direct.AddRange(called.Select(c => new ImpactItem(c.Repo, $"calls {c.Call.Method} {c.Call.TargetRoute}",
            $"{c.Call.ClientType}, configured by {c.Call.ConfigSection}, reaches {c.Call.TargetRepo} {c.Call.TargetEvidence}",
            c.Call.TargetConfidence, $"{c.Call.SourceFile}:{c.Call.Line}")));
        var callers = called.Select(c => (c.Repo, c.Call.TargetRepo!)).ToHashSet();
        var indirect = BestFirst(data.Links.Where(l => l.TargetRepo is not null && owners.Contains(l.TargetRepo) && !callers.Contains((l.Repo, l.TargetRepo)))).DistinctBy(l => (l.Repo, l.TargetRepo))
            .Select(l => Http(l, $"calls {l.TargetRepo} (may use this route)")).ToList();
        var notes = new List<string>
        {
            "A caller given with a file and line was matched to the route. A caller shown only as calling the repo may or may not use it.",
        };
        notes.AddRange(Unmatched(data, endpoints, owners));
        notes.Add(StaticNote);
        return new ImpactResult("endpoint", text, [.. endpoints.Select(e => e.Route).Distinct(StringComparer.OrdinalIgnoreCase).Take(20)], direct, indirect, notes);
    }

    private const int UnmatchedShown = 5;

    // A shortened list says so, or the reader takes it for the whole of it.
    private static IEnumerable<string> Capped(List<string> notes) =>
        notes.Count <= UnmatchedShown ? notes : notes.Take(UnmatchedShown).Append($"{notes.Count - UnmatchedShown} more like the above are not shown.");

    private static bool Serves(EstateEndpoint endpoint, ClientCallFact call) =>
        endpoint.Repo.Equals(call.TargetRepo, StringComparison.OrdinalIgnoreCase)
        && endpoint.Route.Equals(call.TargetRoute, StringComparison.OrdinalIgnoreCase)
        && (endpoint.Method == call.Method || endpoint.Method == "ANY");

    // Calls that might reach these endpoints but could not be matched: to an owning repo, or with the same path to nowhere known.
    private static IEnumerable<string> Unmatched(EstateData data, List<EstateEndpoint> endpoints, HashSet<string> owners)
    {
        var shapes = endpoints.Select(e => Shape(e.Route)).ToHashSet(StringComparer.Ordinal);
        var unmatched = data.ClientCalls.Where(c => c.Call.TargetRoute is null && (c.Call.TargetRepo is null
            ? c.Call.Route is not null && shapes.Contains(Shape(c.Call.Route))
            : owners.Contains(c.Call.TargetRepo))).ToList();
        if (unmatched.Count == 0)
        {
            yield break;
        }

        yield return $"{unmatched.Count} client call(s) that may reach here could not be matched to an endpoint.";
        foreach (var note in Capped([.. unmatched.Select(c => $"Unmatched: {c.Repo} {c.Call.Method} {c.Call.Route ?? "(unknown path)"} at {c.Call.SourceFile}:{c.Call.Line}, because {c.Call.Problem}.")]))
        {
            yield return note;
        }
    }

    private static string Shape(string route) =>
        string.Join('/', RouteTemplate.Segments(route).Select(s => s.StartsWith('{') ? RouteTemplate.Parameter : s));

    private static IEnumerable<EstateLink> BestFirst(IEnumerable<EstateLink> links) => links.OrderBy(l => l.Confidence == LinkResolution.Probable ? 1 : 0);

    private static ImpactItem Http(EstateLink link, string relationship) =>
        new(link.Repo, relationship, link.ConfigKey, link.Confidence, LinkResolution.Evidence(link.SourceFile, link.Line, link.ResolvedBy));

    private static ImpactItem Bus(BusParticipant participant, string relationship, string channel) =>
        new(participant.Repo, relationship, channel, LinkResolution.ConfidenceOfFile(participant.Evidence), participant.Evidence);

    private static List<ImpactItem> Dedupe(IEnumerable<ImpactItem> items) => [.. items.DistinctBy(i => (i.Repo, i.Relationship, i.Detail))];
}
