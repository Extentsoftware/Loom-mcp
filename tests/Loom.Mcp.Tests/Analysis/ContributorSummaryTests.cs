using FluentAssertions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Tests.Analysis;

public sealed class ContributorSummaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static IEnumerable<CommitFact> By(string name, string? email, int daysAgo, int count = 1) =>
        Enumerable.Range(0, count).Select(_ => new CommitFact(name, email, Now.AddDays(-daysAgo)));

    [Fact]
    public void Recent_work_ranks_above_a_larger_amount_of_old_work()
    {
        var result = ContributorSummary.From([.. By("Old Hand", "old@acme.test", 200, 6), .. By("Newer", "new@acme.test", 5, 2)], Now);

        result.Select(c => c.Name).Should().Equal("Newer", "Old Hand");
        result[0].RecentCommits.Should().Be(2);
        result[1].RecentCommits.Should().Be(0);
    }

    [Fact]
    public void One_person_with_two_addresses_or_two_spellings_is_counted_once()
    {
        var result = ContributorSummary.From(
            [.. By("Sam Lee", "sam@acme.test", 10), .. By("sam lee", "123+sam@users.noreply.github.test", 20), .. By("S Lee", "SAM@acme.test", 30)], Now);

        result.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "Sam Lee", Commits = 3, LastCommit = Now.AddDays(-10) });
    }

    [Fact]
    public void Bots_and_commits_older_than_a_year_are_left_out()
    {
        var result = ContributorSummary.From(
            [.. By("dependabot[bot]", "b@acme.test", 1), .. By("Acme Build Service", null, 1), .. By("renovate-bot", null, 1), .. By("Gone", "gone@acme.test", 400)], Now);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Merge_commits_are_not_counted() =>
        ContributorSummary.From([new CommitFact("Sam", null, Now.AddDays(-1), IsMerge: true)], Now).Should().BeEmpty();
}
