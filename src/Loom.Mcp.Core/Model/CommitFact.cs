namespace Loom.Mcp.Core.Model;

/// <summary>One commit on a default branch, as a source reports it. The email only merges a person's commits and is never stored.</summary>
public sealed record CommitFact(string Author, string? Email, DateTimeOffset At, string Sha = "", string Message = "", bool IsMerge = false, DateTimeOffset? CommittedAt = null);
