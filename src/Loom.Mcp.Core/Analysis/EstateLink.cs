using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>A configured HTTP link from one repo to a URL. TargetRepo is set when the URL was matched to a repo.</summary>
public sealed record EstateLink(
    string Repo,
    string? TargetRepo,
    string ConfigKey,
    string SourceFile,
    int Line = 0,
    string? ResolvedBy = null,
    string? Candidates = null)
{
    public string? Confidence => LinkResolution.ConfidenceOf(ResolvedBy);
}
