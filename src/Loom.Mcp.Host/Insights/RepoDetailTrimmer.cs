using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Insights;

/// <summary>Shrinks a <see cref="RepoDetail"/> for agents: the most used and most exposed items first, with the omitted counts said plainly.</summary>
public static class RepoDetailTrimmer
{
    public const int DefaultMaxDbObjects = 8;
    public const int MaxEndpoints = 10;
    public const int MaxBusLinks = 10;
    public const int MaxMeta = 12;

    /// <summary>Keeps the most used database objects. 0 or a negative cap keeps all.</summary>
    public static RepoDetail Cap(RepoDetail detail, int maxDbObjects)
    {
        if (maxDbObjects <= 0 || detail.DbAccess.Count <= maxDbObjects)
        {
            return detail;
        }

        var kept = detail.DbAccess.OrderByDescending(d => d.FileCount).ThenBy(d => d.ObjectName, StringComparer.OrdinalIgnoreCase).Take(maxDbObjects).ToList();
        return detail with { DbAccess = kept, DbAccessOmitted = detail.DbAccess.Count - kept.Count };
    }

    /// <summary>The default view: hosting evidence is dropped (units and the summary carry the kinds), and long lists are capped.</summary>
    public static RepoDetail Compact(RepoDetail detail)
    {
        var omitted = new List<string>();
        var capped = Cap(detail, DefaultMaxDbObjects);
        if (capped.DbAccessOmitted is > 0) omitted.Add($"{capped.DbAccessOmitted} database objects");

        var endpoints = detail.Endpoints.OrderBy(e => e.Visibility == "external" ? 0 : 1).Take(MaxEndpoints).ToList();
        if (detail.Endpoints.Count > endpoints.Count) omitted.Add($"{detail.Endpoints.Count - endpoints.Count} endpoints");

        var bus = detail.BusLinks.Take(MaxBusLinks).ToList();
        if (detail.BusLinks.Count > bus.Count) omitted.Add($"{detail.BusLinks.Count - bus.Count} bus links");

        var meta = detail.Meta?.OrderBy(m => m.Kind == "firmware").Take(MaxMeta).ToList();
        if (detail.Meta is not null && meta is not null && detail.Meta.Count > meta.Count) omitted.Add($"{detail.Meta.Count - meta.Count} meta facts");

        var note = omitted.Count == 0
            ? "Compact view: hosting evidence is left out (see units and summary.hosting)."
            : $"Compact view: hosting evidence is left out, and {string.Join(", ", omitted)} are not shown. Call with full=true for everything.";
        return capped with { Hosting = [], Endpoints = endpoints, BusLinks = bus, Meta = meta, Note = note };
    }
}
