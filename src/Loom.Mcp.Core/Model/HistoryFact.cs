namespace Loom.Mcp.Core.Model;

/// <summary>One merged commit and the tickets its message names.</summary>
public sealed record HistoryFact(string Sha, DateTimeOffset At, string Author, string Subject, IReadOnlyList<string> Tickets);
