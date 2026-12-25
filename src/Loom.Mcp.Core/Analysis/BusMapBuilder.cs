
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Groups bus rows into channels. A row that names both a topic and a message type ties them together,
/// so a consumer found by message type in code and a topic found in appsettings land in the same group.
/// Types match on their short name, unless that name is declared in more than one namespace across the estate:
/// then each namespace is its own type, and a bare mention of the name joins neither.
/// </summary>
public static class BusMapBuilder
{
    public static IReadOnlyList<BusMapGroup> Build(IEnumerable<BusMapRow> rows)
    {
        var all = rows.ToList();
        var ambiguous = AmbiguousNames(all);
        var parent = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in all)
        {
            var nodes = NodesOf(row, ambiguous);
            foreach (var node in nodes)
            {
                parent.TryAdd(node, node);
            }

            if (nodes.Count == 2)
            {
                Union(parent, nodes[0], nodes[1]);
            }
        }

        var publishingRepos = all.Where(r => r.Direction == "publishes").Select(r => r.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all
            .Where(r => NodesOf(r, ambiguous).Count > 0)
            .GroupBy(r => Find(parent, NodesOf(r, ambiguous)[0]), StringComparer.Ordinal)
            .Select(g => ToGroup(g.ToList(), publishingRepos, ambiguous))
            .OrderBy(SortKey, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string SortKey(BusMapGroup group)
    {
        if (group.Topics.Count > 0)
        {
            return group.Topics[0];
        }

        return group.MessageTypes.Count > 0 ? group.MessageTypes[0] : string.Empty;
    }

    private static HashSet<string> AmbiguousNames(List<BusMapRow> rows) =>
        rows.Select(r => r.MessageType)
            .Where(t => t is not null && t.Contains('.', StringComparison.Ordinal))
            .Select(t => t!)
            .Distinct(StringComparer.Ordinal)
            .GroupBy(MessageTypeName.WithoutNamespace, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);

    // The name a type is matched and shown by: short, unless only the namespace tells two types apart.
    private static string? TypeKey(string? type, HashSet<string> ambiguous)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return null;
        }

        var name = MessageTypeName.WithoutNamespace(type);
        return ambiguous.Contains(name) ? type : name;
    }

    private static BusMapGroup ToGroup(List<BusMapRow> rows, HashSet<string> publishingRepos, HashSet<string> ambiguous)
    {
        var publishers = Participants(rows, "publishes");
        var consumers = Participants(rows, "consumes");
        var configured = Participants(rows, "configured")
            .Where(p => !publishers.Any(x => SameRepo(x, p)) && !consumers.Any(x => SameRepo(x, p)))
            .ToList();

        return new BusMapGroup(
            Distinct(rows.Select(r => r.Topic)),
            Distinct(rows.Select(r => TypeKey(r.MessageType, ambiguous))),
            publishers,
            [.. configured.Where(p => publishingRepos.Contains(p.Repo))],
            consumers,
            [.. configured.Where(p => !publishingRepos.Contains(p.Repo))]);
    }

    private static bool SameRepo(BusParticipant a, BusParticipant b) => a.Repo.Equals(b.Repo, StringComparison.OrdinalIgnoreCase);

    private static List<string> Distinct(IEnumerable<string?> values) =>
        [.. values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    private static List<BusParticipant> Participants(List<BusMapRow> rows, string direction) =>
        [.. rows.Where(r => r.Direction == direction)
            .GroupBy(r => (r.Repo, r.Subscription))
            // Code is better proof than configuration, so it is the file shown.
            .Select(g => new BusParticipant(g.Key.Repo, g.Key.Subscription,
                g.Select(r => r.SourceFile).Where(f => f is not null).OrderBy(f => LinkResolution.ConfidenceOfFile(f) == LinkResolution.Certain ? 0 : 1).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault()))
            .OrderBy(p => p.Repo, StringComparer.OrdinalIgnoreCase)];

    private static List<string> NodesOf(BusMapRow row, HashSet<string> ambiguous)
    {
        var nodes = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(row.Topic))
        {
            nodes.Add("t:" + row.Topic.ToUpperInvariant());
        }

        var type = TypeKey(row.MessageType, ambiguous);
        if (type is not null)
        {
            nodes.Add("m:" + type);
        }

        return nodes;
    }

    private static string Find(Dictionary<string, string> parent, string node)
    {
        while (parent[node] != node)
        {
            parent[node] = parent[parent[node]];
            node = parent[node];
        }

        return node;
    }

    private static void Union(Dictionary<string, string> parent, string a, string b)
    {
        var rootA = Find(parent, a);
        var rootB = Find(parent, b);
        if (rootA != rootB)
        {
            parent[rootB] = rootA;
        }
    }
}
