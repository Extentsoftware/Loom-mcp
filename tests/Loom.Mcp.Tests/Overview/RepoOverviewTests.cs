using FluentAssertions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Overview;
using Loom.Mcp.Host.Persistence.Views;
using Xunit;

namespace Loom.Mcp.Tests.Overview;

public sealed class RepoOverviewTests
{
    private static readonly RepoSummary Summary = new("orders-api", null, null, null, [], 0, 0, 0);

    private static RepoDetail Empty() => new(Summary, [], [], [], [], [], []);

    [Fact]
    public void A_repo_with_nothing_found_still_has_every_heading()
    {
        var facts = RepoOverviewBuilder.Facts(Empty(), new DependencyView("orders-api", [], [], [], []), [], new Dictionary<string, string?>());

        var overview = RepoOverviewBuilder.Build(Empty(), "Unknown.", facts, null);

        overview.Should().ContainAll("# orders-api", "## Purpose", "## Place in the system", "## What is inside", "## Build and run", "## Who to ask and known gaps");
    }

    [Fact]
    public void Says_who_calls_it_and_who_is_on_its_channels()
    {
        var view = new DependencyView(
            "orders-api",
            [],
            [new InboundLink("basket", "Orders:Url", "http://orders")],
            [new BusMapGroup(["order-placed"], [], [new BusParticipant("orders-api", null)], [], [new BusParticipant("billing", "s")], [])],
            []);

        var facts = RepoOverviewBuilder.Facts(Empty(), view, [], new Dictionary<string, string?> { ["basket"] = "Holds the basket." });

        facts.Should().Contain("- basket: Holds the basket.").And.Contain("- publishes `order-placed`, consumed by billing");
    }

    [Fact]
    public void Takes_the_purpose_from_the_brief_when_there_is_one()
    {
        var purpose = RepoPurpose.Write(new string('x', 3_000), "Orders - title", "## Purpose\nTakes orders.\n\n## Key parts\n- api", "Guessed.");

        purpose.Should().Contain("Takes orders.").And.Contain("From the README").And.NotContain("api").And.NotContain("Guessed.");
    }

    [Fact]
    public void Labels_an_inferred_purpose_when_the_README_is_thin()
    {
        var purpose = RepoPurpose.Write("# Orders", "Orders", null, "It appears to take orders.");

        purpose.Should().Contain("It appears to take orders.").And.Contain("Inferred by AI");
    }
}
