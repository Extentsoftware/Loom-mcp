using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Insights;

/// <summary>A change report with, when a stage was asked for, what is deployed there now for the repo and those it affects.</summary>
public sealed record ChangeView(ChangeReport Report, IReadOnlyList<PipelineStatusView> Deployed);
