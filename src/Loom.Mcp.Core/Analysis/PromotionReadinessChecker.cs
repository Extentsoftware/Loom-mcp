namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Compares the repo and its dependencies in the stage it would be promoted from and the stage it would go to.
/// A dependency is ready when the target stage already runs the same build as the source stage, or something newer.
/// </summary>
public static class PromotionReadinessChecker
{
    public static PromotionReadiness Check(
        string repo, string targetStage, IReadOnlyList<string> stageOrder,
        IReadOnlyList<PromotionDependency> dependencies, DeploymentLookup deployed)
    {
        var index = stageOrder.ToList().FindIndex(s => s.Equals(targetStage, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return new PromotionReadiness(repo, targetStage, null, "check", [], [$"Unknown stage '{targetStage}'. Stages are {string.Join(", ", stageOrder)}."]);
        }

        var stage = stageOrder[index];
        var source = index > 0 ? stageOrder[index - 1] : null;
        var items = new List<ReadinessItem> { Self(repo, stage, source, deployed) };
        items.AddRange(dependencies.Select(d => Dependency(d, stage, source, deployed)));

        var notes = new List<string>
        {
            "Dependencies come from static analysis of configuration and code, so treat the list as a strong hint, not a guarantee.",
            "A build counts as ready in the target stage when it is the same as in the source stage or newer. Versions are compared by deployment time and build number, not by contract compatibility.",
        };
        if (dependencies.Count == 0)
        {
            notes.Add("No dependencies were found for this repo. It may be standalone, or use patterns the scanner does not read.");
        }

        var blocked = items.Exists(i => i.Status is "behind" or "missing" or "failed");
        var verdict = blocked ? "blocked" : items.Exists(i => i.Status is "unknown" or "running") ? "check" : "ready";
        return new PromotionReadiness(repo, stage, source, verdict, items, notes);
    }

    private static ReadinessItem Self(string repo, string stage, string? source, DeploymentLookup deployed)
    {
        if (source is null)
        {
            var first = deployed.Current(repo, stage);
            return new ReadinessItem(repo, "this repo", first is null ? "unknown" : "ready", first is null ? $"{stage} is the first stage; nothing to compare." : $"{stage} currently has build {first.BuildNumber}.", null, first?.BuildNumber, first?.RunUrl);
        }

        var from = deployed.Current(repo, source);
        var latestFrom = deployed.Latest(repo, source);
        var to = deployed.Current(repo, stage);
        if (from is null)
        {
            var why = latestFrom is { Failed: true } ? $"the latest {source} deployment failed" : latestFrom is { Running: true } ? $"a {source} deployment is still running" : $"it has no successful deployment in {source}";
            return new ReadinessItem(repo, "this repo", latestFrom is { Running: true } ? "running" : latestFrom is null ? "unknown" : "failed", $"Nothing to promote: {why}.", null, to?.BuildNumber, latestFrom?.RunUrl);
        }

        if (to is not null && Same(from, to))
        {
            return new ReadinessItem(repo, "this repo", "ready", $"{stage} already runs build {to.BuildNumber}, the same as {source}.", from.BuildNumber, to.BuildNumber, from.RunUrl);
        }

        return new ReadinessItem(repo, "this repo", "ready", $"Promote build {from.BuildNumber} from {source}{(to is null ? $" ({stage} has nothing yet)" : $" (replaces {to.BuildNumber})")}.", from.BuildNumber, to?.BuildNumber, from.RunUrl);
    }

    private static ReadinessItem Dependency(PromotionDependency dependency, string stage, string? source, DeploymentLookup deployed)
    {
        var repo = dependency.Repo;
        var why = $"Needed because {dependency.Reason}{(dependency.Probable ? " (probable)" : string.Empty)}.";
        if (!deployed.KnowsRepo(repo))
        {
            return new ReadinessItem(repo, "dependency", "unknown", $"No pipeline deployments were found for it in any stage, so its state cannot be checked. {why}", null, null, null);
        }

        var latest = deployed.Latest(repo, stage);
        var to = deployed.Current(repo, stage);
        var from = source is null ? null : deployed.Current(repo, source);
        if (to is null)
        {
            return latest switch
            {
                { Failed: true } => new ReadinessItem(repo, "dependency", "failed", $"Its latest {stage} deployment failed and nothing succeeded before. {why}", from?.BuildNumber, null, latest.RunUrl),
                { Running: true } => new ReadinessItem(repo, "dependency", "running", $"A {stage} deployment is still running. {why}", from?.BuildNumber, null, latest.RunUrl),
                _ => new ReadinessItem(repo, "dependency", "missing", $"Not deployed to {stage} yet{(from is null ? string.Empty : $"; {source} has build {from.BuildNumber}")}. Deploy it first. {why}", from?.BuildNumber, null, from?.RunUrl),
            };
        }

        if (latest is { Failed: true } && latest.At > to.At)
        {
            return new ReadinessItem(repo, "dependency", "failed", $"{stage} runs build {to.BuildNumber}, but a newer deployment failed. {why}", from?.BuildNumber, to.BuildNumber, latest.RunUrl);
        }

        if (from is not null && !Same(from, to) && to.At < from.At)
        {
            return new ReadinessItem(repo, "dependency", "behind", $"{stage} runs build {to.BuildNumber}, but {source} has the newer build {from.BuildNumber}. Promote it first. {why}", from.BuildNumber, to.BuildNumber, from.RunUrl);
        }

        return new ReadinessItem(repo, "dependency", "ready", $"{stage} runs build {to.BuildNumber}{(from is null ? string.Empty : Same(from, to) ? $", the same as {source}" : $", newer than {source}")}. {why}", from?.BuildNumber, to.BuildNumber, to.RunUrl);
    }

    private static bool Same(DeploymentRecord a, DeploymentRecord b) =>
        a.Commit is not null && b.Commit is not null ? a.Commit.Equals(b.Commit, StringComparison.OrdinalIgnoreCase) : a.BuildNumber == b.BuildNumber;
}
