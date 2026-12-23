using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Insights;

/// <summary>What is deployed for one repo (or every repo) in each stage. Error explains why there is no data.</summary>
public sealed record PipelineStatusView(
    string? Repo,
    IReadOnlyList<string> Stages,
    IReadOnlyList<DeploymentRecord> Latest,
    DateTimeOffset FetchedAt,
    string? Error,
    IReadOnlyList<string> Notes);
