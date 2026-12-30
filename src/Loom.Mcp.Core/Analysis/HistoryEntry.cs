namespace Loom.Mcp.Core.Analysis;

/// <summary>A stored commit under one of its tickets. A commit naming two tickets appears twice; one naming none has no ticket.</summary>
public sealed record HistoryEntry(string Repo, string Sha, DateTimeOffset At, string Author, string Subject, string? Ticket);
