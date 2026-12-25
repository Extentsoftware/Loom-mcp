namespace Loom.Mcp.Core.Analysis;

public sealed record ImpactItem(string Repo, string Relationship, string Detail, string? Confidence = null, string? Evidence = null, string? Owners = null, string? Tests = null, string? ActiveContributors = null);
