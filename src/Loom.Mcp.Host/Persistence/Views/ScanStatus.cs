namespace Loom.Mcp.Host.Persistence.Views;

public sealed record ScanStatus(string? StartedAt, string? FinishedAt, int RepoCount, int FailureCount, string? Failures);
