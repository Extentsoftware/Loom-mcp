namespace Loom.Mcp.Host.Persistence.Records;

internal sealed record ScanStatusRow(string StartedAt, string FinishedAt, long RepoCount, long FailureCount, string Failures);
