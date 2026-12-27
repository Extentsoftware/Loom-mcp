using System.Globalization;
using System.Text;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Overview;

/// <summary>Lays the scanned facts about a repo out under the same Markdown headings for every repo. It states only what the catalogue holds.</summary>
public static class RepoOverviewBuilder
{
    private const int Callers = 15;
    private const int Channels = 10;
    private const int Parties = 6;
    private const int SharedRepos = 8;
    private const int Endpoints = 20;
    private const int Objects = 20;
    private const int People = 5;
    private const int SummaryLength = 120;

    public static string Build(RepoDetail detail, string purpose, string facts, string? scannedAt)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(detail.Summary.Name).Append("\n\n");
        if (detail.Role is { } role)
        {
            text.Append("**").Append(role.Label).Append("** (").Append(role.Why).Append(")\n\n");
        }

        if (detail.Summary.Url is { Length: > 0 } url)
        {
            var branch = detail.Summary.Branch is { Length: > 0 } b ? $" (branch {b})" : string.Empty;
            text.Append("Source: ").Append(url).Append(branch).Append("\n\n");
        }

        text.Append("## Purpose\n\n").Append(purpose).Append("\n\n");
        text.Append(facts);
        AppendRun(text, detail.Meta ?? []);
        AppendPeople(text, detail);
        if (scannedAt is { Length: >= 10 } at)
        {
            text.Append("\n_From a static scan of code and configuration on ").Append(at[..10]).Append(", not from the running system._\n");
        }

        return text.ToString();
    }

    /// <summary>The "Place in the system" and "What is inside" sections.</summary>
    public static string Facts(RepoDetail detail, DependencyView dependencies, IReadOnlyList<RepoMetaFact> layout, IReadOnlyDictionary<string, string?> summaries)
    {
        var text = new StringBuilder();
        text.Append("## Place in the system\n\n");
        var empty = text.Length;
        AppendCalls(text, detail.Summary.Name, dependencies, summaries);
        AppendBus(text, detail.Summary.Name, dependencies.BusChannels);
        AppendShared(text, dependencies.SharedDatabaseObjects);
        AppendPackages(text, detail.Summary.Name, dependencies.Packages ?? []);
        if (text.Length == empty)
        {
            text.Append("No links to other repos were found.\n\n");
        }

        text.Append("## What is inside\n\n");
        empty = text.Length;
        AppendDeployments(text, detail);
        AppendLayout(text, layout);
        AppendEndpoints(text, detail.Endpoints);
        AppendData(text, detail.DbAccess);
        if (text.Length == empty)
        {
            text.Append("Nothing was extracted from this repo.\n\n");
        }

        return text.ToString();
    }

    private static void AppendCalls(StringBuilder text, string repo, DependencyView view, IReadOnlyDictionary<string, string?> summaries)
    {
        var callers = view.CalledBy.Select(c => c.Repo).Where(r => !r.Equals(repo, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        List(text, "Called over HTTP by", callers, Callers, c => summaries.GetValueOrDefault(c) is { Length: > 0 } s ? $"{c}: {Shorten(s)}" : c, "catalogue_get_dependencies");

        var targets = view.CallsOut.Select(c => c.TargetRepo).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        List(text, "Calls", targets, Callers, c => summaries.GetValueOrDefault(c) is { Length: > 0 } s ? $"{c}: {Shorten(s)}" : c, "catalogue_get_dependencies");

        var unmatched = view.CallsOut.Where(c => c.TargetRepo is null).Select(c => c.ConfigKey).Distinct(StringComparer.Ordinal).ToList();
        List(text, "Configured URLs not matched to a repo (config key)", unmatched, Channels, c => c, "catalogue_get_dependencies");
    }

    private static void AppendBus(StringBuilder text, string repo, IReadOnlyList<BusMapGroup> channels)
    {
        bool Mine(IEnumerable<BusParticipant> list) => list.Any(p => p.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase));
        string Others(IEnumerable<BusParticipant> list)
        {
            var names = list.Select(p => p.Repo).Where(r => !r.Equals(repo, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return names.Count == 0 ? "no other repo found" : string.Join(", ", names.Take(Parties)) + More(names.Count - Parties);
        }

        static string Name(BusMapGroup g) => string.Join(" / ", g.Topics.Count > 0 ? g.Topics : g.MessageTypes);

        var lines = new List<string>();
        foreach (var channel in channels)
        {
            if (Mine(channel.Publishers))
            {
                lines.Add($"publishes `{Name(channel)}`, consumed by {Others(channel.Consumers)}");
            }
            else if (Mine(channel.ProbablePublishers))
            {
                lines.Add($"probably publishes `{Name(channel)}`, consumed by {Others(channel.Consumers)}");
            }

            if (Mine(channel.Consumers))
            {
                lines.Add($"consumes `{Name(channel)}`, published by {Others(channel.Publishers.Concat(channel.ProbablePublishers))}");
            }
        }

        List(text, "Service Bus", lines, Channels, l => l, "catalogue_get_servicebus_map");
    }

    private static void AppendShared(StringBuilder text, IReadOnlyList<SharedDbObject> shared)
    {
        var repos = shared.GroupBy(s => s.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Repo: g.Key, Names: g.Select(s => s.ObjectName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderByDescending(r => r.Names.Count).ThenBy(r => r.Repo, StringComparer.OrdinalIgnoreCase)
            .ToList();
        List(text, "Shares database objects with (matched by name)", repos, SharedRepos,
            r => $"{r.Repo}: {r.Names.Count} ({string.Join(", ", r.Names.Take(3))}{More(r.Names.Count - 3)})", "catalogue_find_database_usage");
    }

    private static void AppendPackages(StringBuilder text, string repo, IReadOnlyList<PackageLink> packages)
    {
        var built = packages.Where(p => p.Publisher.Equals(repo, StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Package, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"`{g.Key}`, used by {g.Select(p => p.Consumer).Distinct(StringComparer.OrdinalIgnoreCase).Count()} repos")
            .ToList();
        List(text, "Builds packages that others use", built, Channels, l => l, "catalogue_get_dependencies");

        var used = packages.Where(p => p.Consumer.Equals(repo, StringComparison.OrdinalIgnoreCase))
            .Select(p => $"`{p.Package}` from {p.Publisher}{(p.Probable ? " (probable)" : string.Empty)}")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        List(text, "Uses packages built in the estate", used, Channels, l => l, "catalogue_get_dependencies");
    }

    private static void AppendDeployments(StringBuilder text, RepoDetail detail)
    {
        List(text, "Deployable units", detail.Units, Endpoints,
            u => $"{u.Unit.Name}: {u.Unit.Workload} on {u.Unit.Platform} ({u.Endpoints} endpoints, {u.DatabaseObjects} database objects, {u.BusLinks} bus links)", "catalogue_get_repo");
        List(text, "How the units connect", detail.UnitLinks ?? [], Channels, l => $"{l.From} to {l.To} over {l.Protocol}{(l.Detail is null ? string.Empty : $" ({l.Detail})")}", "catalogue_get_repo");
    }

    private static void AppendLayout(StringBuilder text, IReadOnlyList<RepoMetaFact> layout)
    {
        var projects = layout.Where(m => m.Kind == RepoMetaKinds.Project).OrderBy(m => m.SourceFile, StringComparer.OrdinalIgnoreCase).ToList();
        List(text, "Projects", projects, Endpoints, p => $"{p.Value} (`{p.SourceFile}`)", null);

        // The folder names say where things are when there are no project files to say it.
        var folders = layout.Where(m => m.Kind == RepoMetaKinds.Folder)
            .OrderByDescending(m => int.TryParse(m.Value.Split(' ')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .ToList();
        List(text, "Main folders", folders, Channels, f => $"`{f.SourceFile}/` ({f.Value})", null);
    }

    private static void AppendEndpoints(StringBuilder text, IReadOnlyList<EndpointFact> endpoints)
    {
        var routes = endpoints.DistinctBy(e => (e.Method, e.Route)).OrderBy(e => e.Visibility, StringComparer.Ordinal).ThenBy(e => e.Route, StringComparer.OrdinalIgnoreCase).ToList();
        List(text, "Endpoints", routes, Endpoints, e => $"{e.Method} `{e.Route}` ({e.Visibility})", "catalogue_find_endpoints");
    }

    private static void AppendData(StringBuilder text, IReadOnlyList<DbObjectUse> uses)
    {
        var objects = uses.GroupBy(d => (d.ObjectType, d.ObjectName))
            .Select(g => (g.Key.ObjectType, g.Key.ObjectName, Operations: string.Join(", ", g.Select(d => d.Operation).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)), Files: g.Sum(d => d.FileCount)))
            .OrderByDescending(o => o.Files).ThenBy(o => o.ObjectName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        List(text, "Data", objects, Objects, o => $"`{o.ObjectName}` ({o.ObjectType}): {o.Operations}", "catalogue_find_database_usage");
    }

    private static void AppendRun(StringBuilder text, IReadOnlyList<RepoMetaFact> meta)
    {
        text.Append("## Build and run\n\n");
        var empty = text.Length;
        List<string> Values(string kind) => [.. meta.Where(m => m.Kind == kind).Select(m => m.Value).Distinct(StringComparer.Ordinal)];
        List(text, "Commands (from the README)", Values("command"), Channels, v => $"`{v}`", null);
        List(text, "Ports", Values("port"), Channels, v => v, null);
        List(text, "Config sections to set up (names only)", Values("config"), Endpoints, v => $"`{v}`", null);
        List(text, "Pipelines", Values("pipeline"), Channels, v => $"`{v}`", null);
        List(text, "Firmware", Values("firmware"), Channels, v => v, null);
        if (text.Length == empty)
        {
            text.Append("No build or run details were found.\n\n");
        }
    }

    private static void AppendPeople(StringBuilder text, RepoDetail detail)
    {
        text.Append("## Who to ask and known gaps\n\n");
        var empty = text.Length;
        List<string> owners = [.. (detail.Meta ?? []).Where(m => m.Kind == "owner").Select(m => m.Value)];
        List(text, "Owners (CODEOWNERS)", owners, Channels, o => o, null);
        List(text, "Most active recently (not an ownership record)", detail.Contributors ?? [], People,
            c => $"{c.Name} ({c.Commits} commits in 12 months, latest {Date(c.LastCommit)})", null);
        List(text, "The catalogue may be missing", detail.Gaps ?? [], Channels, g => g, null);
        if (text.Length == empty)
        {
            text.Append("No owner or recent contributor was found.\n\n");
        }
    }

    // An empty list writes nothing, so a repo only shows the parts it has.
    private static void List<T>(StringBuilder text, string title, IReadOnlyList<T> items, int limit, Func<T, string> line, string? rest)
    {
        if (items.Count == 0)
        {
            return;
        }

        text.Append("### ").Append(title).Append(" (").Append(items.Count).Append(")\n\n");
        foreach (var item in items.Take(limit))
        {
            text.Append("- ").Append(line(item)).Append('\n');
        }

        if (items.Count > limit)
        {
            text.Append("- and ").Append(items.Count - limit).Append(" more").Append(rest is null ? string.Empty : $" ({rest})").Append('\n');
        }

        text.Append('\n');
    }

    private static string More(int count) => count > 0 ? $" and {count} more" : string.Empty;

    private static string Date(DateTimeOffset at) => at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Shorten(string summary)
    {
        var text = summary.ReplaceLineEndings(" ").Trim();
        return text.Length <= SummaryLength ? text : text[..SummaryLength].TrimEnd() + "…";
    }
}
