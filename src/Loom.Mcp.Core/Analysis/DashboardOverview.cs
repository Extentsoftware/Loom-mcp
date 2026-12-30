namespace Loom.Mcp.Core.Analysis;

/// <summary>What is moving, what is stuck and what is at risk.</summary>
public sealed record DashboardOverview(
    int Active,
    int Stale,
    IReadOnlyList<Hotspot> Hotspots,
    IReadOnlyList<RiskRepo> AtRisk,
    IReadOnlyList<ChartDot> Chart);
