namespace Loom.Mcp.Core.Analysis;

/// <summary>A repo where one person made nearly all of the last year's commits.</summary>
public sealed record SolePerson(string Repo, string Person, int Commits, int Total);
