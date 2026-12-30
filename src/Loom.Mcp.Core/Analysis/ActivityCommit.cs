namespace Loom.Mcp.Core.Analysis;

/// <summary>One merged commit, once for each ticket it names (or once with none).</summary>
public sealed record ActivityCommit(string Repo, string Sha, DateTimeOffset At, string Author, string? Ticket);
