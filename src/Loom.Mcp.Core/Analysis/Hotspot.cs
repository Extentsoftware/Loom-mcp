namespace Loom.Mcp.Core.Analysis;

/// <summary>A busy repo, with its merged commits in each of the last weeks, oldest first.</summary>
public sealed record Hotspot(string Repo, IReadOnlyList<int> Weeks, int Commits, int Tickets);
