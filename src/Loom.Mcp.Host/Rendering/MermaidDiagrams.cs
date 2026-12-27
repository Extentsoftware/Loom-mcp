using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Rendering;

/// <summary>Turns catalogue data into Mermaid diagrams. Diagrams are capped so a busy repo stays readable.</summary>
public static class MermaidDiagrams
{
    private const int MaxChannels = 8;
    private const int MaxVersions = 12;
    private const int MaxParticipants = 6;
    private const int MaxUnitChannels = 8;
    private const int MaxStoresPerFamily = 12;

    /// <summary>One repo in the middle: who calls it, who it calls, and the bus channels it takes part in.</summary>
    public static string Dependencies(DependencyView view)
    {
        var graph = new MermaidGraph();
        var focus = graph.Node(view.Repo, "focus");

        foreach (var caller in view.CalledBy.Select(c => c.Repo).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            graph.Edge(graph.Node(caller), focus, "HTTP");
        }

        foreach (var target in view.CallsOut.Where(l => l.TargetRepo is not null).Select(l => l.TargetRepo!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            graph.Edge(focus, graph.Node(target), "HTTP");
        }

        foreach (var channel in view.BusChannels.Take(MaxChannels))
        {
            AddChannel(graph, channel, view.Repo);
        }

        return graph.ToString();
    }

    /// <summary>One package: who builds it, the versions in use and the repos on each, the ones behind marked.</summary>
    public static string Package(PackageSummary package)
    {
        var graph = new MermaidGraph();
        // The suffix keeps a package from sharing a node with a repo of the same name.
        var focus = graph.Node($"{package.Name} (package)", "focus");
        foreach (var publisher in package.BuiltBy)
        {
            graph.Edge(graph.Node(publisher), focus, "builds");
        }

        var groups = package.Uses
            .GroupBy(u => u.Versions.Count == 0 ? "not stated" : string.Join(", ", u.Versions), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Max(u => u.Lag));
        foreach (var group in groups.Take(MaxVersions))
        {
            // The space keeps a version from sharing a node with a repo of the same name.
            var lag = group.Max(u => u.Lag);
            var version = graph.Node(" " + group.Key, lag == VersionLag.Major ? "aci" : lag > VersionLag.Current ? "topic" : "function");
            graph.Edge(focus, version);
            foreach (var use in group.Take(MaxParticipants * 2))
            {
                graph.Edge(version, graph.Node(use.Repo));
            }

            if (group.Count() > MaxParticipants * 2)
            {
                graph.Edge(version, graph.Node($"+{group.Count() - (MaxParticipants * 2)} more on {group.Key}"), dotted: true);
            }
        }

        return graph.ToString();
    }

    /// <summary>One Service Bus channel: publishers, the topic, consumers with their subscription names.</summary>
    public static string Channel(BusMapGroup channel)
    {
        var graph = new MermaidGraph();
        AddChannel(graph, channel, null);
        return graph.ToString();
    }

    /// <summary>
    /// One repo with what it deploys inside it (a box per unit, coloured by platform when there is more than one), and what each
    /// connects to: callers, calls, Service Bus channels (with their other participants when asked), and data stores. Parts selects which kinds show.
    /// </summary>
    public static string Units(RepoDetail detail, DependencyView dependencies, bool singleUnit = false, DiagramParts parts = DiagramParts.Default)
    {
        var graph = new MermaidGraph();
        var units = new List<(DeploymentUnitFact Unit, string Id)>();
        string repoBox;
        if (detail.Units.Count == 0)
        {
            repoBox = graph.Node(detail.Summary.Name, "focus");
        }
        else
        {
            graph.BeginGroup(detail.Summary.Name);
            units.AddRange(detail.Units.Select(v => (v.Unit, Id: graph.Node(UnitLabel(v.Unit), UnitClass(v.Unit.Platform)))));
            graph.EndGroup();
            repoBox = graph.LastGroupId;
        }

        // Shared code belongs to every unit built from it; a file no unit owns hangs off the repo box.
        List<string> Owners(string sourceFile)
        {
            var owned = units.Where(u => UnitAttribution.UnitsFor([u.Unit], sourceFile).Count > 0).Select(u => u.Id).ToList();
            return owned.Count > 0 ? owned : [repoBox];
        }

        if (parts.HasFlag(DiagramParts.Containers))
        {
            AddUnitLinks(graph, detail, units);
        }

        if (parts.HasFlag(DiagramParts.ServiceBus))
        {
            AddBus(graph, detail, dependencies, Owners, parts.HasFlag(DiagramParts.BusPeers));
        }

        if (parts.HasFlag(DiagramParts.Calls))
        {
            foreach (var call in detail.ServiceLinks.Where(s => s.TargetRepo is not null))
            {
                var target = graph.Node(call.TargetRepo!);
                foreach (var owner in Owners(call.SourceFile))
                {
                    graph.Edge(owner, target, "HTTP");
                }
            }
        }

        if (parts.HasFlag(DiagramParts.Callers))
        {
            foreach (var caller in dependencies.CalledBy.DistinctBy(c => c.Repo))
            {
                var unit = units.FirstOrDefault(u => caller.Url.Contains(u.Unit.Name, StringComparison.OrdinalIgnoreCase));
                if (singleUnit && unit.Id is null)
                {
                    continue;
                }

                graph.Edge(graph.Node(caller.Repo), unit.Id ?? repoBox, "HTTP");
            }
        }

        AddDataStores(graph, detail, units, repoBox, parts);
        return graph.ToString();
    }

    // A unit filtered out of the list still appears when the chosen one talks to it.
    private static void AddUnitLinks(MermaidGraph graph, RepoDetail detail, List<(DeploymentUnitFact Unit, string Id)> units)
    {
        string Box(string name) => units.FirstOrDefault(u => u.Unit.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Id ?? graph.Node(name);

        foreach (var link in detail.UnitLinks ?? [])
        {
            graph.Edge(Box(link.From), Box(link.To), Join(link.Protocol, link.Detail), dotted: link.Protocol == "depends on");
        }
    }

    private static void AddBus(MermaidGraph graph, RepoDetail detail, DependencyView dependencies, Func<string, List<string>> owners, bool withPeers)
    {
        var links = detail.BusLinks.Where(l => (l.Topic ?? l.MessageType) is not null)
            .DistinctBy(l => (l.Direction, l.Topic, l.MessageType, l.SourceFile))
            .Take(MaxUnitChannels * 4)
            .ToList();
        foreach (var link in links)
        {
            var group = GroupOf(dependencies, link);
            var channel = graph.Node((group is { Topics.Count: > 0 } ? group.Topics[0] : null) ?? link.Topic ?? MessageTypeName.WithoutNamespace(link.MessageType!), "topic");
            var type = link.MessageType is not null && (group?.Topics.Count > 0 || link.Topic is not null) && link.MessageType is not null ? MessageTypeName.WithoutNamespace(link.MessageType) : null;
            foreach (var owner in owners(link.SourceFile))
            {
                switch (link.Direction)
                {
                    case "publishes":
                        graph.Edge(owner, channel, Join("publishes", type), dotted: true);
                        break;
                    case "consumes":
                        graph.Edge(channel, owner, Join(type, link.Subscription), dotted: true);
                        break;
                    default:
                        graph.Edge(owner, channel, Join("configured", type), dotted: true);
                        break;
                }
            }
        }

        // The other repos on each channel, so the diagram answers "who consumes this" and not only "what does this touch".
        // The message types shown are the channel's: the tie between one repo and one type is not always provable.
        foreach (var group in withPeers ? dependencies.BusChannels : [])
        {
            var shown = links.Where(l => GroupOf(dependencies, l) == group).Select(l => (group.Topics.Count > 0 ? group.Topics[0] : null) ?? l.Topic ?? MessageTypeName.WithoutNamespace(l.MessageType!)).FirstOrDefault();
            if (shown is null)
            {
                continue;
            }

            var channel = graph.Node(shown, "topic");
            var types = group.Topics.Count > 0 ? TypeList(group.MessageTypes) : null;
            foreach (var p in group.Publishers.Concat(group.ProbablePublishers).Where(p => !IsThis(p, detail)).Take(MaxParticipants))
            {
                graph.Edge(graph.Node(p.Repo), channel, Join("publishes", types), dotted: true);
            }

            foreach (var p in group.Consumers.Where(p => !IsThis(p, detail)).Take(MaxParticipants))
            {
                graph.Edge(channel, graph.Node(p.Repo), Join(types, p.Subscription), dotted: true);
            }
        }
    }

    private static BusMapGroup? GroupOf(DependencyView dependencies, BusLinkFact link) =>
        dependencies.BusChannels.FirstOrDefault(g =>
            (link.Topic is not null && g.Topics.Contains(link.Topic, StringComparer.OrdinalIgnoreCase))
            || (link.MessageType is not null && (g.MessageTypes.Contains(link.MessageType, StringComparer.OrdinalIgnoreCase)
                || g.MessageTypes.Contains(MessageTypeName.WithoutNamespace(link.MessageType), StringComparer.OrdinalIgnoreCase))));

    private static string? TypeList(IReadOnlyList<string> types) =>
        types.Count == 0 ? null : string.Join(", ", types.Take(2)) + (types.Count > 2 ? ", ..." : string.Empty);

    private static string? Join(string? first, string? second)
    {
        var parts = new[] { first, second }.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static bool IsThis(BusParticipant participant, RepoDetail detail) =>
        participant.Repo.Equals(detail.Summary.Name, StringComparison.OrdinalIgnoreCase);

    private static void AddDataStores(MermaidGraph graph, RepoDetail detail, List<(DeploymentUnitFact Unit, string Id)> units, string repoBox, DiagramParts parts)
    {
        foreach (var family in StoreFamilies.Where(f => parts.HasFlag(f.Part)))
        {
            var objects = detail.DbAccess.Where(d => family.Types.Contains(d.ObjectType)).ToList();
            var named = objects.Where(d => !d.ObjectName.StartsWith('(')).ToList();
            var shown = named.Count > 0 ? named : objects;
            foreach (var store in shown.Take(MaxStoresPerFamily))
            {
                var label = store.ObjectName.StartsWith('(') ? family.Unnamed : store.ObjectName;
                var node = graph.Node($"{label}\n{family.Label}", "store", cylinder: true);
                var owners = store.Units.Count > 0
                    ? units.Where(u => store.Units.Contains(u.Unit.Name, StringComparer.OrdinalIgnoreCase)).Select(u => u.Id).ToList()
                    : [];
                foreach (var owner in owners.Count > 0 ? owners : [repoBox])
                {
                    graph.Edge(owner, node, store.Operation is "read" or "write" or "exec" ? store.Operation : null);
                }
            }

            if (shown.Count > MaxStoresPerFamily)
            {
                graph.Edge(repoBox, graph.Node($"+{shown.Count - MaxStoresPerFamily} more {family.Label}", "store"));
            }
        }
    }

    private sealed record StoreFamily(DiagramParts Part, string Label, string Unnamed, string[] Types);

    private static readonly StoreFamily[] StoreFamilies =
    [
        new(DiagramParts.SqlDatabases, "SQL database", "SQL database", ["database"]),
        new(DiagramParts.SqlObjects, "SQL", "SQL", ["table", "procedure"]),
        new(DiagramParts.Elasticsearch, "Elasticsearch", "Elasticsearch", ["elasticsearch", "index"]),
        new(DiagramParts.Cosmos, "Cosmos DB", "Cosmos DB", ["cosmosdb", "cosmos-database", "cosmos-container"]),
        new(DiagramParts.Redis, "Redis", "Redis", ["redis"]),
    ];

    public static bool HasContent(DependencyView view) =>
        view.CalledBy.Count > 0 || view.CallsOut.Any(l => l.TargetRepo is not null) || view.BusChannels.Count > 0;

    private static void AddChannel(MermaidGraph graph, BusMapGroup channel, string? focusRepo)
    {
        var label = ChannelLabel(channel);
        var topic = graph.Node(label, "topic");
        var types = channel.Topics.Count > 0 ? TypeList(channel.MessageTypes) : null;

        foreach (var p in Pick(channel.Publishers, focusRepo))
        {
            graph.Edge(graph.Node(p.Repo, p.Repo == focusRepo ? "focus" : null), topic, Join("publishes", types), dotted: true);
        }

        foreach (var p in Pick(channel.ProbablePublishers, focusRepo))
        {
            graph.Edge(graph.Node(p.Repo, p.Repo == focusRepo ? "focus" : null), topic, Join("probably publishes", types), dotted: true);
        }

        foreach (var p in Pick(channel.Consumers, focusRepo))
        {
            graph.Edge(topic, graph.Node(p.Repo, p.Repo == focusRepo ? "focus" : null), Join(types, p.Subscription), dotted: true);
        }
    }

    private static string UnitLabel(DeploymentUnitFact unit) => $"{unit.Name}\n{unit.Platform} - {unit.Workload}";

    private static string UnitClass(string platform) => platform switch
    {
        "kubernetes" => "kubernetes",
        "azure-container-instance" or "azure-container-app" => "aci",
        "azure-function" => "function",
        "firmware" => "firmware",
        _ => "container",
    };

    private static string ChannelLabel(BusMapGroup channel)
    {
        var names = channel.Topics.Count > 0 ? channel.Topics : channel.MessageTypes;
        return names.Count == 0 ? "(unnamed channel)" : string.Join(" / ", names.Take(2));
    }

    // Keep the focus repo, then fill up to the cap in name order.
    private static IEnumerable<BusParticipant> Pick(IReadOnlyList<BusParticipant> participants, string? focusRepo) =>
        participants
            .OrderByDescending(p => string.Equals(p.Repo, focusRepo, StringComparison.OrdinalIgnoreCase))
            .Take(MaxParticipants);
}
