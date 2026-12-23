namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// State of one repo for a promotion. Status is ready, behind, missing, failed, running or unknown.
/// FromCommit is what the source stage holds, ToCommit what the target stage holds.
/// </summary>
public sealed record ReadinessItem(string Repo, string Role, string Status, string Detail, string? FromBuild, string? ToBuild, string? RunUrl);
