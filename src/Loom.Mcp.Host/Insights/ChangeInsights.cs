using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Insights;

/// <summary>Adds live deployment data to a change report, so the rollout order can be checked against what is running.</summary>
public static class ChangeInsights
{
    private const int ReposShown = 10;

    public static async Task<ChangeView> WithDeploymentsAsync(ChangeReport report, PipelineInsights pipelines, string? stage, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(stage))
        {
            return new ChangeView(report, []);
        }

        var repos = report.Findings.SelectMany(f => f.Affected).Select(a => a.Repo).Prepend(report.Repo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var deployed = new List<PipelineStatusView>();
        foreach (var repo in repos.Take(ReposShown))
        {
            var view = await pipelines.StatusAsync(repo, stage, ct);
            deployed.Add(view);
            if (view.Error is not null)
            {
                break;
            }
        }

        var notes = new List<string>(report.Notes)
        {
            "Deployments show what is running, not whether it still uses what changed. catalogue_get_promotion_readiness checks a repo's dependencies for a stage.",
        };
        if (repos.Count > ReposShown)
        {
            notes.Add($"Deployments are shown for {ReposShown} of {repos.Count} repos.");
        }

        return new ChangeView(report with { Notes = notes }, deployed);
    }
}
