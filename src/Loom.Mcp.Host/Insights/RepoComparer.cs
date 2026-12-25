using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Insights;

public static class RepoComparer
{
    public static RepoComparison Compare(RepoDetail a, RepoDetail b)
    {
        var dbA = Db(a);
        var dbB = Db(b);
        var topicsA = Topics(a);
        var topicsB = Topics(b);
        var callsA = Calls(a);
        var callsB = Calls(b);
        var hostA = a.Hosting.Select(h => h.Kind).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hostB = b.Hosting.Select(h => h.Kind).ToHashSet(StringComparer.OrdinalIgnoreCase);

        string? link = null;
        if (callsA.Contains(b.Summary.Name))
        {
            link = $"{a.Summary.Name} calls {b.Summary.Name} over HTTP";
        }
        else if (callsB.Contains(a.Summary.Name))
        {
            link = $"{b.Summary.Name} calls {a.Summary.Name} over HTTP";
        }

        var onlyA = Only(a.Summary.Name, dbA, dbB, topicsA, topicsB, callsA, callsB);
        var onlyB = Only(b.Summary.Name, dbB, dbA, topicsB, topicsA, callsB, callsA);
        return new RepoComparison(
            a.Summary.Name, b.Summary.Name, a.Role?.Label, b.Role?.Label,
            [.. dbA.Intersect(dbB, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            [.. topicsA.Intersect(topicsB, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            [.. callsA.Intersect(callsB, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            [.. hostA.Intersect(hostB, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            onlyA, onlyB, link);
    }

    private static HashSet<string> Db(RepoDetail d) =>
        d.DbAccess.Where(x => x.ObjectType != "database" && !x.ObjectName.StartsWith('(')).Select(x => x.ObjectName).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> Topics(RepoDetail d) =>
        d.BusLinks.Select(x => x.Topic ?? (x.MessageType is null ? null : MessageTypeName.WithoutNamespace(x.MessageType))).Where(x => x is not null).Select(x => x!).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> Calls(RepoDetail d) =>
        d.ServiceLinks.Where(x => x.TargetRepo is not null).Select(x => x.TargetRepo!).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static List<string> Only(string repo, HashSet<string> db, HashSet<string> otherDb, HashSet<string> topics, HashSet<string> otherTopics, HashSet<string> calls, HashSet<string> otherCalls) =>
    [
        .. db.Except(otherDb, StringComparer.OrdinalIgnoreCase).Take(15).Select(x => $"uses {x}"),
        .. topics.Except(otherTopics, StringComparer.OrdinalIgnoreCase).Take(10).Select(x => $"bus {x}"),
        .. calls.Except(otherCalls, StringComparer.OrdinalIgnoreCase).Take(10).Select(x => $"calls {x}"),
    ];
}
