using FluentAssertions;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Tests.Analysis;

public class HistoryBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly string[] FiveRepos = ["a", "b", "c", "d", "e"];

    private static HistoryEntry At(string repo, string sha, int daysAgo, string? ticket) =>
        new(repo, sha, Now.AddDays(-daysAgo), "Sam", $"subject {sha}", ticket);

    [Fact]
    public void A_repo_lists_its_tickets_newest_first_with_the_other_repos_and_counts_the_rest()
    {
        HistoryEntry[] entries = [At("api", "c3", 1, "VEL-2"), At("api", "c2", 3, null), At("api", "c1", 5, "VEL-1"), At("api", "c0", 9, "VEL-2")];
        var repos = new Dictionary<string, IReadOnlyList<string>> { ["VEL-1"] = ["api"], ["VEL-2"] = ["api", "db", "ui"] };

        var report = HistoryBuilder.ForRepo("api", entries, repos, limit: 10);

        report.Tickets.Select(t => t.Ticket).Should().Equal("VEL-2", "VEL-1");
        report.Tickets[0].Should().BeEquivalentTo(new { First = Now.AddDays(-9), Last = Now.AddDays(-1), Commits = 2, Broad = false });
        report.Tickets[0].OtherRepos.Should().Equal("db", "ui");
        report.Tickets[0].Changes.Select(c => c.Sha).Should().Equal("c3", "c0");
        report.UnticketedCommits.Should().Be(1);
        report.TicketsOmitted.Should().Be(0);
    }

    [Fact]
    public void Long_lists_are_capped_and_say_how_much_was_left_out()
    {
        var entries = Enumerable.Range(1, 8).Select(i => At("api", $"c{i}", i, "VEL-1")).Append(At("api", "x", 20, "VEL-2")).ToList();

        var report = HistoryBuilder.ForRepo("api", entries, new Dictionary<string, IReadOnlyList<string>>(), limit: 1);

        var ticket = report.Tickets.Should().ContainSingle().Subject;
        ticket.Commits.Should().Be(8);
        ticket.Changes.Should().HaveCount(HistoryBuilder.ChangesPerTicket);
        report.TicketsOmitted.Should().Be(1);
    }

    [Fact]
    public void A_very_wide_ticket_is_cut_down_and_says_by_how_much()
    {
        var names = Enumerable.Range(10, 40).Select(i => $"r{i}").ToList();
        var entries = names.SelectMany(r => Enumerable.Range(0, 9).Select(i => At(r, $"{r}-{i}", i, "VEL-1"))).ToList();

        var ticket = HistoryBuilder.ForTicket("VEL-1", entries, repo: null, limit: 30);
        var repo = HistoryBuilder.ForRepo("r10", [.. entries.Where(e => e.Repo == "r10")], new Dictionary<string, IReadOnlyList<string>> { ["VEL-1"] = names }, limit: 30);

        ticket.Repos.Should().HaveCount(30);
        ticket.ReposOmitted.Should().Be(10);
        ticket.Repos[0].Changes.Should().HaveCount(HistoryBuilder.ChangesPerTicket);
        repo.Tickets[0].OtherRepos.Should().HaveCount(HistoryBuilder.OtherReposShown);
        repo.Tickets[0].OtherReposOmitted.Should().Be(39 - HistoryBuilder.OtherReposShown);
    }

    [Fact]
    public void A_ticket_lists_every_repo_and_is_broad_from_five()
    {
        var entries = FiveRepos.Select((r, i) => At(r, $"s{i}", i, "VEL-1")).ToList();

        var report = HistoryBuilder.ForTicket("VEL-1", entries, repo: null, limit: 30);
        var one = HistoryBuilder.ForTicket("VEL-1", entries, repo: "C", limit: 30);

        report.Broad.Should().BeTrue();
        report.Repos.Select(r => r.Repo).Should().Equal(entries.Select(e => e.Repo));
        one.Broad.Should().BeTrue();
        one.Repos.Should().ContainSingle().Which.Repo.Should().Be("c");
        HistoryBuilder.ForTicket("VEL-1", [.. entries.Take(4)], repo: null, limit: 30).Broad.Should().BeFalse();
    }
}
