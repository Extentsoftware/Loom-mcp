using System.ComponentModel;
using Loom.Mcp.Host.Insights;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class PipelineTools
{
    [McpServerTool(Name = "catalogue_get_pipeline_status", ReadOnly = true)]
    [Description("What is deployed in each stage (for example DEV, UAT, PROD; the list is configured), read live from Azure DevOps: the latest deployment per stage with build, commit, result, time and run link. Omit repo for every repo. If error is set, say so plainly (the credential may lack Environments and Build read access).")]
    public static Task<PipelineStatusView> GetPipelineStatusAsync(
        PipelineInsights insights,
        [Description("Optional exact repo name.")] string? repo = null,
        [Description("Optional stage name, for example DEV, UAT or PROD.")] string? stage = null,
        CancellationToken cancellationToken = default) =>
        insights.StatusAsync(repo, stage, cancellationToken);

    [McpServerTool(Name = "catalogue_get_promotion_readiness", ReadOnly = true)]
    [Description("Can this repo be promoted to a stage? Compares it and its dependencies (services it calls, publishers it consumes, db-* repos owning its tables) between the source and target stage. Each item is ready, behind, missing, failed, running or unknown, with a reason; verdict is ready, blocked or check. Dependencies are a strong hint, not proof. Read-only: it never deploys.")]
    public static async Task<PromotionView> GetPromotionReadinessAsync(
        PipelineInsights insights,
        [Description("Exact repo name.")] string repo,
        [Description("Target stage name, for example UAT or PROD.")] string stage,
        CancellationToken cancellationToken = default)
    {
        var view = await insights.PromotionAsync(repo, stage, cancellationToken);
        return view.Readiness is null && view.Error is not null && view.Error.StartsWith("No repo", StringComparison.Ordinal) ? throw new McpException(view.Error) : view;
    }
}
