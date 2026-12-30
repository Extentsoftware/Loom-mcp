namespace Loom.Mcp.Core.Analysis;

/// <summary>A repo on the activity against dependence chart; both measures run from 0 to 1.</summary>
public sealed record ChartDot(string Repo, int Callers, int RecentCommits, double Activity, double Dependence, int Signs);
