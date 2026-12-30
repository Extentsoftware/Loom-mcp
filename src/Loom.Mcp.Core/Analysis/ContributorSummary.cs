using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Who has been committing to a repo, with recent work counting for more.</summary>
public static class ContributorSummary
{
    public const int PeriodDays = 365;
    public const int RecentDays = 90;
    public const int Shown = 10;

    // More are stored than shown, so that merging one person's aliases has all of their commits to add up.
    private const int Stored = 50;
    private const int RecentWeight = 3;

    public static IReadOnlyList<ContributorFact> From(IEnumerable<CommitFact> commits, DateTimeOffset now)
    {
        var people = commits
            .Where(c => c.At >= now.AddDays(-PeriodDays) && !c.IsMerge && !IsBot(c))
            .GroupBy(c => (string.IsNullOrWhiteSpace(c.Email) ? c.Author : c.Email).Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.MaxBy(c => c.At)!.Author.Trim(), Commits: g.ToList()))
            // The same person often commits from two addresses, a work one and a hosting service's private one.
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var all = g.SelectMany(p => p.Commits).ToList();
                return new ContributorFact(g.Key, all.Count, all.Count(c => c.At >= now.AddDays(-RecentDays)), all.Max(c => c.At));
            });
        return Rank(people, Stored);
    }

    public static IReadOnlyList<ContributorFact> Rank(IEnumerable<ContributorFact> people, int take) =>
        [.. people
            .Where(p => p.Name.Length > 0)
            .OrderByDescending(p => p.Commits + (RecentWeight * p.RecentCommits))
            .ThenByDescending(p => p.LastCommit)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(take)];

    internal static bool IsBot(CommitFact c) =>
        c.Author.Contains("[bot]", StringComparison.OrdinalIgnoreCase)
        || c.Author.Contains("Build Service", StringComparison.OrdinalIgnoreCase)
        || c.Author.Equals("dependabot", StringComparison.OrdinalIgnoreCase)
        || c.Author.StartsWith("renovate", StringComparison.OrdinalIgnoreCase);
}
