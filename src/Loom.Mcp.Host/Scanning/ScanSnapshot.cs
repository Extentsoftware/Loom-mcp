using Loom.Mcp.Core.Scanning;

namespace Loom.Mcp.Host.Scanning;

/// <summary>What the scan monitor knows right now. Immutable so the UI can read it without locking.</summary>
public sealed record ScanSnapshot(
    ScanState State,
    string Trigger,
    string Phase,
    int Total,
    int Done,
    int Failed,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? Error,
    IReadOnlyList<ScanFailure> Failures,
    string Unit = "repos")
{
    public static ScanSnapshot Idle { get; } = new(ScanState.Idle, string.Empty, "Idle", 0, 0, 0, null, null, null, []);
}
