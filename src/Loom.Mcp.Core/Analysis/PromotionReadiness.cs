namespace Loom.Mcp.Core.Analysis;

/// <summary>Verdict is ready, blocked or check. Blockers and Checks say why in plain words.</summary>
public sealed record PromotionReadiness(
    string Repo,
    string TargetStage,
    string? SourceStage,
    string Verdict,
    IReadOnlyList<ReadinessItem> Items,
    IReadOnlyList<string> Notes);
