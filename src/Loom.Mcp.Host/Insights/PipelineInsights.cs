using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Sources;

namespace Loom.Mcp.Host.Insights;

/// <summary>Joins live pipeline data with the catalogue's dependency data. Shared by the MCP tools and the pages.</summary>
public sealed class PipelineInsights(IPipelineStatusSource pipelines, ICatalogueReader catalogue)
{
    public async Task<PipelineStatusView> StatusAsync(string? repo, string? stage, CancellationToken ct)
    {
        var snapshot = await pipelines.GetAsync(ct);
        if (snapshot.Error is not null)
        {
            return new PipelineStatusView(repo, snapshot.Stages, [], snapshot.FetchedAt, snapshot.Error, []);
        }

        var lookup = repo is null ? snapshot.Lookup() : await WithStageRunsAsync(snapshot, [repo], ct);
        var repos = repo is null ? [.. snapshot.Records.Select(r => r.Repo).Distinct(StringComparer.OrdinalIgnoreCase)] : new List<string> { repo };
        var stages = stage is null ? snapshot.Stages : [.. snapshot.Stages.Where(s => s.Equals(stage, StringComparison.OrdinalIgnoreCase))];
        var latest = repos.SelectMany(r => stages.SelectMany(s => WithLastSuccess(lookup, r, s))).ToList();
        var notes = new List<string>(snapshot.Warnings);
        if (repo is not null && !lookup.KnowsRepo(repo))
        {
            notes.Add($"No deployments to {string.Join(", ", snapshot.Stages)} were found for '{repo}'. It may not deploy through a pipeline with environments or stages named after them, or its environments are not mapped to stages.");
        }

        return new PipelineStatusView(repo, snapshot.Stages, latest, snapshot.FetchedAt, null, notes);
    }

    private static IEnumerable<DeploymentRecord> WithLastSuccess(DeploymentLookup lookup, string repo, string stage)
    {
        var current = lookup.Current(repo, stage);
        foreach (var run in lookup.LatestPerPipeline(repo, stage))
        {
            yield return run;
            if (!run.Succeeded && current is not null && current.Pipeline.Equals(run.Pipeline, StringComparison.OrdinalIgnoreCase))
            {
                yield return current;
            }
        }
    }

    public async Task<PromotionView> PromotionAsync(string repo, string stage, CancellationToken ct)
    {
        var snapshot = await pipelines.GetAsync(ct);
        if (snapshot.Error is not null)
        {
            return new PromotionView(null, snapshot.Error, null);
        }

        var estate = await catalogue.GetEstateAsync(ct);
        var exact = estate.Repos.FirstOrDefault(r => r.Equals(repo, StringComparison.OrdinalIgnoreCase));
        if (exact is null)
        {
            return new PromotionView(null, $"No repo named '{repo}' in the catalogue.", snapshot.FetchedAt);
        }

        var dependencies = PromotionDependencyFinder.Find(estate, exact);
        var lookup = await WithStageRunsAsync(snapshot, [exact, .. dependencies.Select(d => d.Repo)], ct);
        var readiness = PromotionReadinessChecker.Check(exact, stage, snapshot.Stages, dependencies, lookup);
        if (snapshot.Unread.Count > 0)
        {
            readiness = readiness with { Notes = [.. snapshot.Unread, .. readiness.Notes] };
        }

        return new PromotionView(readiness, null, snapshot.FetchedAt);
    }

    /// <summary>
    /// Adds stage runs from recent builds for stages a repo has no environment deployment for: its pipeline deploys through
    /// plain stages, or the environment's newest records (capped per environment) no longer reach back to its last deployment.
    /// Stages that already have a record are left as the environment records say.
    /// </summary>
    private async Task<DeploymentLookup> WithStageRunsAsync(PipelineSnapshot snapshot, IEnumerable<string> repos, CancellationToken ct)
    {
        var known = snapshot.Lookup();
        var gaps = repos.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(r => (Repo: r, Missing: snapshot.Stages.Where(s => known.Latest(r, s) is null).ToList()))
            .Where(g => g.Missing.Count > 0)
            .ToList();
        if (gaps.Count == 0)
        {
            return known;
        }

        var extra = await Task.WhenAll(gaps.Select(async g =>
            (await pipelines.GetStageRunsAsync(g.Repo, ct)).Where(r => g.Missing.Contains(r.Stage, StringComparer.OrdinalIgnoreCase))));
        return new DeploymentLookup([.. snapshot.Records, .. extra.SelectMany(x => x)]);
    }
}
