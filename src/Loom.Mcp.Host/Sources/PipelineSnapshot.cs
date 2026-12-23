using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Sources;

/// <summary>What the pipelines say right now. Error is set when the data could not be read, with a reason a person can act on.</summary>
public sealed record PipelineSnapshot(IReadOnlyList<string> Stages, IReadOnlyList<DeploymentRecord> Records, DateTimeOffset FetchedAt, string? Error, IReadOnlyList<string> Warnings)
{
    public DeploymentLookup Lookup() => new(Records);
}
