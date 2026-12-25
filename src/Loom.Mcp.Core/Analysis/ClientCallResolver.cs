using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Ties each client call to one endpoint: the client's configuration section names a URL that
/// <see cref="ServiceLinkResolver"/> has already matched to a repo, then method and path pick the endpoint there.
/// Run it after the service links. Anything missing or ambiguous is recorded as a problem, not guessed.
/// </summary>
public static partial class ClientCallResolver
{
    public static void Resolve(IReadOnlyList<RepoFacts> repos)
    {
        var byName = repos.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var repo in repos)
        {
            for (var i = 0; i < repo.ClientCalls.Count; i++)
            {
                repo.ClientCalls[i] = Resolve(repo.ClientCalls[i], repo, byName);
            }
        }
    }

    private static ClientCallFact Resolve(ClientCallFact call, RepoFacts caller, Dictionary<string, RepoFacts> repos)
    {
        if (call.ConfigSection is null)
        {
            return call with { Problem = call.Problem ?? "no typed client registration names its configuration section" };
        }

        if (call.ConfigSection.Contains(';', StringComparison.Ordinal))
        {
            return call with { Problem = call.Problem ?? "its registration reads several configuration sections" };
        }

        // Only a key that names a base address counts: a token or callback URL beside it says nothing about these calls.
        var links = caller.ServiceLinks
            .Where(l => l.ConfigKey.StartsWith(call.ConfigSection + ":", StringComparison.OrdinalIgnoreCase)
                && BaseKeyRegex().IsMatch(l.ConfigKey[(call.ConfigSection.Length + 1)..]))
            .ToList();
        var targets = links.Select(l => l.TargetRepo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (targets.Count != 1 || targets[0] is not { } name || !repos.TryGetValue(name, out var target))
        {
            var why = targets.Count > 1 ? "its configuration section holds base addresses that do not agree on one repo" : "its configuration section has no base address that matches a repo";
            return call with { Problem = call.Problem ?? why };
        }

        var confidence = links.All(l => l.Confidence == LinkResolution.Certain) ? LinkResolution.Certain : LinkResolution.Probable;
        var placed = call with { TargetConfidence = confidence };
        return call.Route is null ? placed with { TargetRepo = target.Name } : Match(placed, call.Route, links[0].Url, target);
    }

    private static ClientCallFact Match(ClientCallFact call, string route, string baseUrl, RepoFacts target)
    {
        var candidates = target.Endpoints.Where(e => e.Method == call.Method || e.Method == "ANY").ToList();

        // A path without a leading slash is added to the path of the base address. A gateway may strip the front of that
        // path, so try all of it first and then drop one part at a time.
        var prefix = route.StartsWith('/') ? [] : BasePathRegex().Match(baseUrl).Groups[1].Value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var skip = 0; skip <= prefix.Length; skip++)
        {
            var path = string.Join('/', prefix.Skip(skip).Append(route));
            var segments = RouteTemplate.Segments(path);
            var scored = candidates.Select(e => (Endpoint: e, Score: RouteTemplate.Score(segments, RouteTemplate.Segments(e.Route))))
                .Where(x => x.Score is not null).ToList();
            if (scored.Count == 0)
            {
                continue;
            }

            // A route made only of parameters would accept any path, so at least one fixed part has to agree.
            if (scored.Max(s => s.Score) == 0)
            {
                continue;
            }

            var best = scored.Where(x => x.Score == scored.Max(s => s.Score)).Select(x => x.Endpoint).ToList();
            var routes = best.Select(e => e.Route).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (routes.Count > 1)
            {
                return call with { TargetRepo = target.Name, Problem = $"the path fits several routes ({string.Join(", ", routes)})" };
            }

            var evidence = string.Join("; ", best.Select(e => $"{e.SourceFile}:{e.Line}").Distinct(StringComparer.OrdinalIgnoreCase));
            // Dropping part of the base path assumes a gateway strips it, which nothing here proves.
            var confidence = skip == 0 ? call.TargetConfidence : LinkResolution.Probable;
            return call with { TargetRepo = target.Name, TargetRoute = routes[0], TargetEvidence = evidence, TargetConfidence = confidence };
        }

        return call with { TargetRepo = target.Name, Problem = $"no {call.Method} endpoint in {target.Name} has this path" };
    }

    [GeneratedRegex(@"^(Api|Service)?(Base)?(Url|Uri|Address|Endpoint)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex BaseKeyRegex();

    [GeneratedRegex(@"^https?://[^/]+(/[^?#]*)?", RegexOptions.IgnoreCase)]
    private static partial Regex BasePathRegex();
}
