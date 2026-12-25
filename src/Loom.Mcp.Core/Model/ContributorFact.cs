namespace Loom.Mcp.Core.Model;

/// <summary>Someone's commits to a repo's default branch, counted at the last scan.</summary>
public sealed record ContributorFact(string Name, int Commits, int RecentCommits, DateTimeOffset LastCommit);
