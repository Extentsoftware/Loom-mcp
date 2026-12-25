namespace Loom.Mcp.Core.Model;

/// <summary>
/// A configured URL to another service. The resolver fills in TargetRepo and how it was matched; when several repos fit,
/// it names them in Candidates and leaves the target empty.
/// </summary>
public sealed record ServiceLinkFact(
    string ConfigKey,
    string Url,
    string? TargetRepo,
    string SourceFile,
    int Line = 0,
    string? ResolvedBy = null,
    string? Candidates = null)
{
    public string? Confidence => LinkResolution.ConfidenceOf(ResolvedBy);
}
