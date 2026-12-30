namespace Loom.Mcp.Core.Analysis;

/// <summary>A repo that others depend on and that has at least one warning sign.</summary>
public sealed record RiskRepo(string Repo, int Callers, IReadOnlyList<RiskSign> Signs);
