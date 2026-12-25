namespace Loom.Mcp.Core.Model;

/// <summary>One commit as a source reports it. Only used to count contributors; the email is never stored.</summary>
public sealed record CommitFact(string Author, string? Email, DateTimeOffset At);
