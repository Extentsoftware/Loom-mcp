using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Sources;

public interface IPipelineStatusSource
{
    /// <summary>Deployments recorded against Azure DevOps environments, for every repo.</summary>
    Task<PipelineSnapshot> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    /// For pipelines that deploy through plain stages ("Deploy to uat") instead of environments: the stage runs of one
    /// repo's recent builds. Empty when the repo has no such pipeline or Azure DevOps cannot be read.
    /// </summary>
    Task<IReadOnlyList<DeploymentRecord>> GetStageRunsAsync(string repo, CancellationToken cancellationToken);
}
