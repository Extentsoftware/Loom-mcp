namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>A repo configured to call another, with what it is for so a reader need not look each caller up.</summary>
public sealed record CallerBrief(string Repo, string? Summary, IReadOnlyList<string> ConfigKeys, string? Confidence = null, IReadOnlyList<string>? Evidence = null);
