namespace Loom.Mcp.Core.Analysis;

public sealed record ImpactItem(string Repo, string Relationship, string Detail, string? Confidence = null, string? Evidence = null);
