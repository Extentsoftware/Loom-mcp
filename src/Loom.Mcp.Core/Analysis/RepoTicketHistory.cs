namespace Loom.Mcp.Core.Analysis;

/// <summary>One repo's merged work under a ticket.</summary>
public sealed record RepoTicketHistory(string Repo, DateTimeOffset First, DateTimeOffset Last, int Commits, IReadOnlyList<HistoryCommit> Changes);
