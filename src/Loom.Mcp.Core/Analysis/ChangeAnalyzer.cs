using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Maps the files of a diff onto what the catalogue read from those files: routes, message contracts, publishers, tables,
/// configured URLs and packages. The catalogue holds the last scanned code, so the match is by file, not by line.
/// </summary>
public static partial class ChangeAnalyzer
{
    public const string Breaking = "breaking";
    public const string Review = "review";

    public static ChangeReport Analyze(EstateData data, string name, string diff)
    {
        var repo = data.Repos.FirstOrDefault(r => r.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (repo is null)
        {
            return new ChangeReport(name, [], [], [], [$"No repo named '{name}'."]);
        }

        var files = DiffParser.Parse(diff);
        if (files.Count == 0)
        {
            return new ChangeReport(repo, [], [], [], ["No files found in the diff. Pass the output of 'git diff base...head'."]);
        }

        var findings = new List<ChangeFinding>();
        var uncovered = new List<string>();
        foreach (var file in files)
        {
            var found = new List<ChangeFinding>();
            var known = Endpoints(data, repo, file, found);
            known |= Messages(data, repo, file, found);
            known |= Tables(data, repo, file, found);
            known |= Settings(data, repo, file, found);
            known |= data.ClientCalls.Any(c => Same(c.Repo, repo) && Same(c.Call.SourceFile, file.Path));
            findings.AddRange(found);
            if (!known)
            {
                uncovered.Add(file.Path);
            }
        }

        Packages(data, repo, files, findings);
        var notes = new List<string>
        {
            "The catalogue holds the code as last scanned and is matched to the diff by file path.",
            uncovered.Count > 0
                ? $"Nothing is catalogued for {uncovered.Count} changed file(s). That does not make them safe: shared code, reflection and run-time values are not seen."
                : "Every changed file has something catalogued, which still does not show every use of it.",
        };
        findings = [.. findings.OrderBy(f => f.Risk == Breaking ? 0 : 1).Select(f => f with { Affected = PeopleAndTests.Annotate(data, f.Affected) })];
        var tests = files.Select(f => PeopleAndTests.TestsFor(data, repo, f.Path)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        notes.AddRange(PeopleAndTests.Notes([.. findings.SelectMany(f => f.Affected)]));
        return new ChangeReport(repo, findings, Rollout(findings), uncovered, notes, tests, Units(data, repo, files, notes));
    }

    private static bool Endpoints(EstateData data, string repo, DiffFile file, List<ChangeFinding> findings)
    {
        var endpoints = data.Endpoints.Where(e => Same(e.Repo, repo) && Same(e.SourceFile, file.Path)).ToList();
        if (endpoints.Count == 0)
        {
            return false;
        }

        var routeRemoved = file.Removed.Any(l => RouteDeclarationRegex().IsMatch(l));
        foreach (var endpoint in endpoints)
        {
            var callers = data.ClientCalls
                .Where(c => c.Call.TargetRoute is not null && Same(c.Call.TargetRepo, repo) && Same(c.Call.TargetRoute, endpoint.Route)
                    && (endpoint.Method == "ANY" || c.Call.Method == endpoint.Method))
                .Select(c => new ImpactItem(c.Repo, $"calls {c.Call.Method} {c.Call.TargetRoute}", c.Call.ClientType, c.Call.TargetConfidence, $"{c.Call.SourceFile}:{c.Call.Line}"))
                .ToList();
            if (callers.Count > 0 || routeRemoved)
            {
                var what = routeRemoved ? $"A route declaration was removed or changed; {endpoint.Method} {endpoint.Route} is served from this file" : $"The code behind {endpoint.Method} {endpoint.Route} changed";
                findings.Add(new ChangeFinding(routeRemoved ? Breaking : Review, what, file.Path, callers));
            }
        }

        return true;
    }

    private static bool Messages(EstateData data, string repo, DiffFile file, List<ChangeFinding> findings)
    {
        var fields = data.MessageFields.Where(f => Same(f.Repo, repo) && Same(f.Field.SourceFile, file.Path)).ToList();
        var links = data.BusRows.Where(b => Same(b.Repo, repo) && Same(b.SourceFile, file.Path)).ToList();
        if (fields.Count == 0 && links.Count == 0)
        {
            return false;
        }

        foreach (var (type, what, breaking) in MessageChanges.In(file, [.. fields.Select(f => f.Field)]))
        {
            var others = type.Split(" or ").SelectMany(t => OthersOnMessage(data, repo, t)).Distinct().ToList();
            findings.Add(new ChangeFinding(breaking ? Breaking : Review, what, file.Path, others));
        }

        foreach (var link in links.Where(l => l.Direction == "publishes" && (l.MessageType ?? l.Topic) is not null).DistinctBy(l => (l.Topic, l.MessageType)))
        {
            var group = BusMapBuilder.Build(data.BusRows).FirstOrDefault(g =>
                (link.MessageType is not null && g.MessageTypes.Contains(link.MessageType)) || (link.Topic is not null && g.Topics.Contains(link.Topic, StringComparer.OrdinalIgnoreCase)));
            var consumers = group?.Consumers.Where(c => !Same(c.Repo, repo))
                .Select(c => new ImpactItem(c.Repo, "consumes it", link.MessageType ?? link.Topic!, LinkResolution.ConfidenceOfFile(c.Evidence), c.Evidence)).ToList() ?? [];
            if (consumers.Count > 0)
            {
                findings.Add(new ChangeFinding(Review, $"The publisher of {link.MessageType ?? link.Topic} changed", file.Path, consumers));
            }
        }

        return true;
    }

    private static List<ImpactItem> OthersOnMessage(EstateData data, string repo, string type) =>
    [
        .. ContractAnalyzer.Analyze(data, type).Where(c => c.Name == type).SelectMany(c =>
            c.Consumers.Select(r => (Repo: r, Role: "consumes it")).Concat(c.Publishers.Select(r => (Repo: r, Role: "publishes it"))))
            .Where(x => !Same(x.Repo, repo))
            .Distinct()
            .Select(x => new ImpactItem(x.Repo, x.Role, type, LinkResolution.Probable)),
    ];

    private static bool Tables(EstateData data, string repo, DiffFile file, List<ChangeFinding> findings)
    {
        var mine = data.DbUses.Where(d => Same(d.Repo, repo) && Same(d.SourceFile, file.Path) && d.ObjectType != "database" && !d.ObjectName.StartsWith('(')).ToList();
        var changes = SchemaChanges.In(file.Added);
        var names = mine.Where(d => d.Operation is "write" or "exec" or "owns").Select(d => d.ObjectName)
            .Concat(data.DbUses.Select(d => d.ObjectName).Where(n => changes.Any(c => SchemaChanges.Matches(n, c.Name))))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var matched = false;
        foreach (var name in names)
        {
            var removes = changes.Any(c => c.Destructive && SchemaChanges.Matches(name, c.Name));
            matched |= changes.Any(c => SchemaChanges.Matches(name, c.Name));
            var users = data.DbUses.Where(d => !Same(d.Repo, repo) && Same(d.ObjectName, name)).DistinctBy(d => d.Repo)
                .Select(d => new ImpactItem(d.Repo, $"{d.Operation}s it", d.ObjectName, LinkResolution.Probable, d.SourceFile)).ToList();
            if (users.Count > 0)
            {
                findings.Add(new ChangeFinding(removes ? Breaking : Review, removes ? $"{name}: something is dropped or renamed" : $"{name}, or code that changes it, changed", file.Path, users));
            }
        }

        return mine.Count > 0 || matched;
    }

    private static bool Settings(EstateData data, string repo, DiffFile file, List<ChangeFinding> findings)
    {
        var links = data.Links.Where(l => Same(l.Repo, repo) && Same(l.SourceFile, file.Path)).ToList();
        foreach (var link in links)
        {
            var key = link.ConfigKey[(link.ConfigKey.LastIndexOf(':') + 1)..];
            if (link.TargetRepo is not null && file.Removed.Any(l => l.Contains($"\"{key}\"", StringComparison.Ordinal)))
            {
                findings.Add(new ChangeFinding(Review, $"A setting like {link.ConfigKey}, which points at {link.TargetRepo}, changed", file.Path,
                    [new ImpactItem(link.TargetRepo, "is what it points at", link.ConfigKey, link.Confidence, LinkResolution.Evidence(link.SourceFile, link.Line, link.ResolvedBy))]));
            }
        }

        return links.Count > 0;
    }

    private static void Packages(EstateData data, string repo, IReadOnlyList<DiffFile> files, List<ChangeFinding> findings)
    {
        if (!files.Any(f => f.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.Path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        foreach (var package in PackageLinkResolver.Resolve(data.Packages).Where(l => Same(l.Publisher, repo)).GroupBy(l => l.Package, StringComparer.OrdinalIgnoreCase))
        {
            findings.Add(new ChangeFinding(Review, $"This repo builds {package.Key}; users are affected if the change is in it and they upgrade", package.Key,
                [.. package.DistinctBy(l => l.Consumer).Select(l => new ImpactItem(l.Consumer, "uses the package", package.Key, LinkResolution.Probable))]));
        }
    }

    private static List<string> Units(EstateData data, string repo, IReadOnlyList<DiffFile> files, List<string> notes)
    {
        var units = data.Units.Where(u => Same(u.Repo, repo)).Select(u => u.Unit).ToList();
        if (units.Count == 0)
        {
            return [];
        }

        var outside = files.Count(f => UnitAttribution.UnitsFor(units, f.Path).Count == 0);
        if (outside > 0)
        {
            notes.Add($"{outside} changed file(s) belong to no known deployment unit.");
        }

        return [.. units.Select(u => (Unit: u, Count: files.Count(f => UnitAttribution.UnitsFor([u], f.Path).Count > 0)))
            .Where(x => x.Count > 0)
            .Select(x => $"{x.Unit.Name} ({x.Unit.Platform} {x.Unit.Workload}): {x.Count} changed file(s)")];
    }

    // Whoever reads something that is going away has to stop reading it before it goes.
    private static List<string> Rollout(List<ChangeFinding> findings)
    {
        var first = findings.Where(f => f.Risk == Breaking).SelectMany(f => f.Affected).Select(a => a.Repo).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return first.Count == 0
            ? []
            : [$"1. Change and deploy {string.Join(", ", first)} so they no longer need what is removed.", "2. Then deploy this change.", "If that cannot be done first, keep the old route, field or table alongside the new one."];
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\[\s*(?:Http(?:Get|Post|Put|Delete|Patch)|Route)\b|\.Map(?:Get|Post|Put|Delete|Patch)\s*\(")]
    private static partial Regex RouteDeclarationRegex();
}
