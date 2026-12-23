namespace Loom.Mcp.Core.Analysis;

/// <summary>A configured HTTP link from one repo to a URL. TargetRepo is set when the URL was matched to a repo.</summary>
public sealed record EstateLink(string Repo, string? TargetRepo, string ConfigKey, string SourceFile);
