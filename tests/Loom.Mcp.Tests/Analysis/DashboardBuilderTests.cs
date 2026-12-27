using FluentAssertions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Tests.Analysis;

public sealed class DashboardBuilderTests
{
    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static EstateContributor By(string repo, string name, int commits) => new(repo, new ContributorFact(name, commits, 0, At));

    [Fact]
    public void It_picks_out_channels_with_one_end_and_repos_that_rest_on_one_person()
    {
        var estate = new EstateData(
            ["api", "web", "old", "unread"],
            [new EstateLink("web", "api", "Api:Url", "appsettings.json"), new EstateLink("web", "api", "Api:Url", "appsettings.Dev.json")],
            [new BusMapRow("api", "publishes", "orders", null, null, "a.cs"), new BusMapRow("web", "consumes", "stock", null, null, "b.cs")],
            [],
            [],
            Contributors: [By("api", "Sam", 18), By("api", "Kim", 2), By("web", "Sam", 6), By("web", "Kim", 6)]);

        var summary = DashboardBuilder.Build(estate, new HashSet<string> { "unread" });

        summary.NoConsumer.Should().ContainSingle().Which.Topics.Should().Equal("orders");
        summary.NoPublisher.Should().ContainSingle().Which.Topics.Should().Equal("stock");
        summary.MostCalled.Should().Equal(new RankedItem("api", 1));
        summary.SolePeople.Should().Equal(new SolePerson("api", "Sam", 18, 20));
        summary.QuietRepos.Should().Equal("old");
    }

    [Fact]
    public void Without_any_history_no_repo_is_called_quiet()
    {
        var summary = DashboardBuilder.Build(new EstateData(["a", "b"], [], [], [], []), new HashSet<string>());

        summary.HasHistory.Should().BeFalse();
        summary.QuietRepos.Should().BeEmpty();
    }
}
