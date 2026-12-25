namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// What a diff touches that the catalogue knows about, the order to roll it out in, and the files nothing is known about.
/// </summary>
public sealed record ChangeReport(
    string Repo,
    IReadOnlyList<ChangeFinding> Findings,
    IReadOnlyList<string> Rollout,
    IReadOnlyList<string> FilesNotCovered,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string>? TestsToRun = null,
    IReadOnlyList<string>? UnitsAffected = null);
