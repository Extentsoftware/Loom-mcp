using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Persistence.Views;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Host.Persistence;

/// <summary>Compares the catalogue about to be replaced with the new scan, so people can see what changed.</summary>
public static class ChangeDetector
{
    public const int MaxChangesPerScan = 1000;

    public static HashSet<ChangeKey> FromScan(ScanResult result)
    {
        var keys = new HashSet<ChangeKey>();
        foreach (var repo in result.Repos)
        {
            keys.Add(new ChangeKey(repo.Name, "repo", repo.Name));
            keys.UnionWith(repo.Endpoints.Select(e => new ChangeKey(repo.Name, "endpoint", $"{e.Visibility} {e.Method} {e.Route}")));
            keys.UnionWith(repo.DbAccess.Select(d => new ChangeKey(repo.Name, "database", $"{d.ObjectType} {d.ObjectName} ({d.Operation})")));
            keys.UnionWith(repo.BusLinks.Select(b => new ChangeKey(repo.Name, "servicebus", BusDetail(b.Direction, b.Topic, b.MessageType))));
            keys.UnionWith(repo.ServiceLinks.Select(l => new ChangeKey(repo.Name, "service link", LinkDetail(l.ConfigKey, l.TargetRepo, l.Url))));
        }

        return keys;
    }

    public static async Task<HashSet<ChangeKey>> FromDatabaseAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken ct)
    {
        var keys = new HashSet<ChangeKey>();
        async Task<IEnumerable<IDictionary<string, object?>>> Rows(string sql) =>
            (await connection.QueryAsync(new CommandDefinition(sql, transaction: transaction, cancellationToken: ct))).Cast<IDictionary<string, object?>>();
        static string S(IDictionary<string, object?> r, string c) => r[c] is null or DBNull ? string.Empty : Convert.ToString(r[c], System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        keys.UnionWith((await Rows("SELECT Name FROM Repos")).Select(r => new ChangeKey(S(r, "Name"), "repo", S(r, "Name"))));
        keys.UnionWith((await Rows("SELECT Repo, Visibility, Method, Route FROM Endpoints")).Select(r => new ChangeKey(S(r, "Repo"), "endpoint", $"{S(r, "Visibility")} {S(r, "Method")} {S(r, "Route")}")));
        keys.UnionWith((await Rows("SELECT Repo, ObjectType, ObjectName, Operation FROM DbAccess")).Select(r => new ChangeKey(S(r, "Repo"), "database", $"{S(r, "ObjectType")} {S(r, "ObjectName")} ({S(r, "Operation")})")));
        keys.UnionWith((await Rows("SELECT Repo, Direction, Topic, MessageType FROM BusLinks")).Select(r => new ChangeKey(S(r, "Repo"), "servicebus", BusDetail(S(r, "Direction"), NullIfEmpty(S(r, "Topic")), NullIfEmpty(S(r, "MessageType"))))));
        keys.UnionWith((await Rows("SELECT Repo, ConfigKey, TargetRepo, Url FROM ServiceLinks")).Select(r => new ChangeKey(S(r, "Repo"), "service link", LinkDetail(S(r, "ConfigKey"), NullIfEmpty(S(r, "TargetRepo")), S(r, "Url")))));
        return keys;
    }

    /// <summary>A repo that is new or gone is one line; the facts of a repo present in both scans are compared one by one.</summary>
    public static IReadOnlyList<ChangeEntry> Diff(HashSet<ChangeKey> before, HashSet<ChangeKey> after, string at)
    {
        if (before.Count == 0)
        {
            return [];
        }

        var oldRepos = before.Where(k => k.Kind == "repo").Select(k => k.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newRepos = after.Where(k => k.Kind == "repo").Select(k => k.Repo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changes = new List<ChangeEntry>();
        changes.AddRange(newRepos.Except(oldRepos, StringComparer.OrdinalIgnoreCase).Select(r => new ChangeEntry(at, r, "repo", "added", "New repo")));
        changes.AddRange(oldRepos.Except(newRepos, StringComparer.OrdinalIgnoreCase).Select(r => new ChangeEntry(at, r, "repo", "removed", "Repo no longer found")));
        var shared = oldRepos.Intersect(newRepos, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        changes.AddRange(after.Except(before).Where(k => k.Kind != "repo" && shared.Contains(k.Repo)).Select(k => new ChangeEntry(at, k.Repo, k.Kind, "added", k.Detail)));
        changes.AddRange(before.Except(after).Where(k => k.Kind != "repo" && shared.Contains(k.Repo)).Select(k => new ChangeEntry(at, k.Repo, k.Kind, "removed", k.Detail)));
        return [.. changes.OrderBy(c => c.Repo, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Kind, StringComparer.Ordinal).Take(MaxChangesPerScan)];
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static string BusDetail(string direction, string? topic, string? messageType) =>
        $"{direction} {topic ?? messageType}{(topic is not null && messageType is not null ? $" ({messageType})" : string.Empty)}";

    private static string LinkDetail(string configKey, string? target, string url) => $"{configKey} -> {target ?? url}";
}
