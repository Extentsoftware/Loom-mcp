using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Rendering;
using FluentAssertions;

namespace Loom.Mcp.Tests.Rendering;

public class EstateDiagramsTests
{
    private static readonly EstateData Data = new(
        ["shop-api", "shop-ui", "billing-api", "billing-worker"],
        [new EstateLink("shop-ui", "shop-api", "ApiUrl", "a.js"), new EstateLink("shop-api", "billing-api", "BillingUrl", "appsettings.json")],
        [new BusMapRow("billing-api", "publishes", "invoices", null, null), new BusMapRow("billing-worker", "consumes", "invoices", "sub", null)],
        [],
        []);

    [Fact]
    public void Systems_diagram_has_a_box_per_system_and_labelled_edges()
    {
        var diagram = EstateDiagrams.Systems(SystemGrouper.Group(Data));

        diagram.Should().Contain("shop").And.Contain("billing").And.Contain("1 HTTP");
    }

    [Fact]
    public void System_diagram_groups_members_and_shows_outside_systems_as_one_box()
    {
        var shop = SystemGrouper.Group(Data).Single(s => s.Name == "shop");

        var diagram = EstateDiagrams.System(shop, Data);

        diagram.Should().Contain("subgraph").And.Contain("shop-ui").And.Contain("shop-api").And.Contain("billing").And.NotContain("billing-worker");
    }

    [Fact]
    public void Flow_diagram_marks_the_start_and_labels_bus_hops_with_the_channel()
    {
        var steps = FlowTracer.Trace(Data, "billing-api", 2, upstream: false);

        var diagram = EstateDiagrams.Flow("billing-api", steps);

        diagram.Should().Contain("billing-worker").And.Contain("invoices").And.Contain("focus");
    }
}
