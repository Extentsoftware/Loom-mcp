namespace Loom.Mcp.Core.Analysis;

/// <summary>A repo that should already be deployed before another is promoted, and why the catalogue thinks so.</summary>
public sealed record PromotionDependency(string Repo, string Reason, bool Probable);
