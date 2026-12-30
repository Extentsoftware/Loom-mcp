using FluentAssertions;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Tests.Analysis;

public sealed class OverviewBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static ActivityCommit Commit(string repo, string sha, int daysAgo, string? ticket = null, string author = "Sam") =>
        new(repo, sha, Now.AddDays(-daysAgo), author, ticket);

    private static DashboardSummary Summary(
        IReadOnlyList<RankedItem>? called = null, IReadOnlyList<SolePerson>? sole = null,
        IReadOnlyList<string>? quiet = null, IReadOnlyList<RankedItem>? behind = null) =>
        new([], [], called ?? [], [], [], behind ?? [], sole ?? [], quiet ?? [], true);

    [Fact]
    public void A_commit_naming_two_tickets_counts_once_and_lands_in_its_week()
    {
        var overview = OverviewBuilder.Build(
            Summary(),
            [Commit("api", "a", 1, "ABC-1"), Commit("api", "a", 1, "ABC-2"), Commit("api", "b", 10), Commit("api", "old", 200), Commit("web", "c", 45)],
            new HashSet<string>(), Now);

        overview.Active.Should().Be(1);
        var api = overview.Hotspots[0];
        api.Should().Match<Hotspot>(h => h.Repo == "api" && h.Commits == 2 && h.Tickets == 2);
        api.Weeks.Should().HaveCount(12);
        api.Weeks[11].Should().Be(1);
        api.Weeks[10].Should().Be(1);
    }

    [Fact]
    public void Only_a_depended_on_repo_with_a_warning_sign_is_at_risk()
    {
        var summary = Summary(
            called: [new("busy", 9), new("quiet", 6), new("sole", 5), new("small", 4), new("fine", 8)],
            sole: [new("sole", "Sam", 9, 10)],
            quiet: ["quiet", "lonely"],
            behind: [new("busy", 2), new("small", 1)]);

        var overview = OverviewBuilder.Build(summary, [], new HashSet<string> { "quiet" }, Now);

        overview.Stale.Should().Be(2);
        overview.AtRisk.Select(r => r.Repo).Should().Equal("quiet", "sole", "busy");
        overview.AtRisk[0].Signs.Select(s => s.Text).Should().Equal("No commits in a year", "No README");
        overview.AtRisk[1].Signs.Single().Text.Should().Be("One person wrote 90%");
    }

    [Fact]
    public void A_left_out_repo_is_not_counted_charted_or_listed()
    {
        var summary = Summary(called: [new("acme-specs", 9), new("core", 6)], quiet: ["acme-specs", "core"]);

        var overview = OverviewBuilder.Build(
            summary, [Commit("acme-specs", "a", 1), Commit("web", "b", 1)], new HashSet<string>(), Now,
            ActivityExclusions.Parse(" ACME-Specs \r\n\n"));

        overview.Active.Should().Be(1);
        overview.Stale.Should().Be(1);
        overview.Hotspots.Select(h => h.Repo).Should().Equal("web");
        overview.AtRisk.Select(r => r.Repo).Should().Equal("core");
        overview.Chart.Select(d => d.Repo).Should().BeEquivalentTo("core", "web");
    }

    [Fact]
    public void The_chart_places_the_busiest_right_and_the_most_called_top()
    {
        var overview = OverviewBuilder.Build(
            Summary(called: [new("core", 16)]), [Commit("web", "a", 1), Commit("web", "b", 2)], new HashSet<string>(), Now);

        overview.Chart.Should().Contain(d => d.Repo == "core" && d.Dependence == 1 && d.Activity == 0)
            .And.Contain(d => d.Repo == "web" && d.Activity == 1 && d.Dependence == 0);
    }
}
