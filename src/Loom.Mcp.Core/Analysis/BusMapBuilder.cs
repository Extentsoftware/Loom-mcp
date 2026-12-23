namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Groups bus rows into channels. A row that names both a topic and a message type ties them together,
/// so a consumer found by message type in code and a topic found in appsettings land in the same group.
/// </summary>
public static class BusMapBuilder
{
    public static IReadOnlyList<BusMapGroup> Build(IEnumerable<BusMapRow> rows)
    {
        var all = rows.ToList();
        var parent = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in all)
        {
            var nodes = NodesOf(row);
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
            .Where(r => NodesOf(r).Count > 0)
            .GroupBy(r => Find(parent, NodesOf(r)[0]), StringComparer.Ordinal)
            .Select(g => ToGroup(g.ToList(), publishingRepos))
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

    private static BusMapGroup ToGroup(List<BusMapRow> rows, HashSet<string> publishingRepos)
    {
        var publishers = Participants(rows, "publishes");
        var consumers = Participants(rows, "consumes");
        var configured = Participants(rows, "configured")
            .Where(p => !publishers.Any(x => SameRepo(x, p)) && !consumers.Any(x => SameRepo(x, p)))
            .ToList();

        return new BusMapGroup(
            Distinct(rows.Select(r => r.Topic)),
            Distinct(rows.Select(r => r.MessageType)),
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
            .Select(r => new BusParticipant(r.Repo, r.Subscription))
            .Distinct()
            .OrderBy(p => p.Repo, StringComparer.OrdinalIgnoreCase)];

    private static List<string> NodesOf(BusMapRow row)
    {
        var nodes = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(row.Topic))
        {
            nodes.Add("t:" + row.Topic.ToUpperInvariant());
        }

        if (!string.IsNullOrWhiteSpace(row.MessageType))
        {
            nodes.Add("m:" + row.MessageType);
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
