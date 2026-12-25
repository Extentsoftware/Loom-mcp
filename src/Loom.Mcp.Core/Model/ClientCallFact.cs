namespace Loom.Mcp.Core.Model;

/// <summary>
/// One HTTP request a client class makes. <see cref="Route"/> is null when the path is only known at run time.
/// The resolver fills in the target; <see cref="Problem"/> says why it could not, so an unmatched call is never silently dropped.
/// </summary>
public sealed record ClientCallFact(
    string ClientType,
    string Method,
    string? Route,
    string? ConfigSection,
    string SourceFile,
    int Line,
    string? Problem = null,
    string? TargetRepo = null,
    string? TargetRoute = null,
    string? TargetEvidence = null,
    string? TargetConfidence = null);
