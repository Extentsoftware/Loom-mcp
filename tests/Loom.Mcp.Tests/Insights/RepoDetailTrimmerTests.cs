using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Persistence.Views;
using FluentAssertions;

namespace Loom.Mcp.Tests.Insights;

public class RepoDetailTrimmerTests
{
    private static RepoDetail Detail(int dbObjects) =>
        new(new RepoSummary("r", null, null, null, [], 0, dbObjects, 0), [], [], [],
            [.. Enumerable.Range(0, dbObjects).Select(i => new DbObjectUse("table", $"dbo.T{i:000}", "read", FileCount: i, "f.cs", []))],
            [], []);

    [Fact]
    public void Keeps_the_most_used_objects_and_says_how_many_were_left_out()
    {
        var capped = RepoDetailTrimmer.Cap(Detail(40), 15);

        capped.DbAccess.Should().HaveCount(15);
        capped.DbAccess[0].FileCount.Should().Be(39);
        capped.DbAccessOmitted.Should().Be(25);
    }

    [Fact]
    public void Leaves_a_small_list_untouched()
    {
        var capped = RepoDetailTrimmer.Cap(Detail(10), 15);

        capped.DbAccess.Should().HaveCount(10);
        capped.DbAccessOmitted.Should().BeNull();
    }

    [Fact]
    public void Zero_means_no_cap()
    {
        var capped = RepoDetailTrimmer.Cap(Detail(40), 0);

        capped.DbAccess.Should().HaveCount(40);
        capped.DbAccessOmitted.Should().BeNull();
    }
}

public class RepoDetailCompactTests
{
    private static RepoDetail Big() =>
        new(new RepoSummary("r", null, null, null, ["kubernetes"], 30, 20, 15), [new("kubernetes", "chart.yaml")], [],
            [.. Enumerable.Range(0, 30).Select(i => new Loom.Mcp.Core.Model.EndpointFact(i < 25 ? "internal" : "external", "GET", $"/r{i}", "c.cs"))],
            [.. Enumerable.Range(0, 20).Select(i => new DbObjectUse("table", $"dbo.T{i:000}", "read", FileCount: i, "f.cs", []))],
            [.. Enumerable.Range(0, 15).Select(i => new Loom.Mcp.Core.Model.BusLinkFact("publishes", $"t{i}", null, null, "b.cs"))], []);

    [Fact]
    public void Compact_caps_every_long_list_and_drops_hosting_evidence()
    {
        var compact = RepoDetailTrimmer.Compact(Big());

        compact.Hosting.Should().BeEmpty();
        compact.Endpoints.Should().HaveCount(RepoDetailTrimmer.MaxEndpoints);
        compact.DbAccess.Should().HaveCount(RepoDetailTrimmer.DefaultMaxDbObjects);
        compact.BusLinks.Should().HaveCount(RepoDetailTrimmer.MaxBusLinks);
        compact.Note.Should().Contain("20 endpoints").And.Contain("12 database objects").And.Contain("5 bus links").And.Contain("full=true");
    }

    [Fact]
    public void Compact_lists_external_endpoints_first()
    {
        var compact = RepoDetailTrimmer.Compact(Big());

        compact.Endpoints.Take(5).Should().OnlyContain(e => e.Visibility == "external");
    }
}
