namespace Loom.Mcp.Core.Analysis;

public sealed record HistoryCommit(string Sha, DateTimeOffset At, string Author, string Subject);
