namespace Loom.Mcp.Core.Analysis;

/// <summary>One ticket's merged work in one repo. Broad marks a ticket spread over so many repos that it is likely a sweep.</summary>
public sealed record TicketHistory(string Ticket, DateTimeOffset First, DateTimeOffset Last, int Commits, bool Broad, IReadOnlyList<string> OtherRepos, int OtherReposOmitted, IReadOnlyList<HistoryCommit> Changes);
