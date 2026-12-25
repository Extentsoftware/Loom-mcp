using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;
using Loom.Mcp.Host.Rendering;
using FluentAssertions;

namespace Loom.Mcp.Tests.Rendering;

public class MermaidDiagramsTests
{
    private static BusMapGroup Channel() => new(
        ["acme.topic"], ["SomeEvent"],
        [new BusParticipant("pub-api", null)],
        [new BusParticipant("maybe-api", null)],
        [new BusParticipant("sub-api", "my-sub")],
        []);

    [Fact]
    public void Dependency_diagram_shows_callers_callees_and_bus_channels()
    {
        var view = new DependencyView(
            "orders-api",
            [new ServiceLinkFact("Services:Billing", "http://billing-api", "billing-api", "appsettings.json"),
             new ServiceLinkFact("Services:Unknown", "http://who", null, "appsettings.json")],
            [new InboundLink("web-bff", "Services:Orders", "http://orders-api")],
            [Channel()],
            []);

        var diagram = MermaidDiagrams.Dependencies(view);

        diagram.Should().StartWith("flowchart LR");
        diagram.Should().Contain("\"orders-api\"").And.Contain("\"billing-api\"").And.Contain("\"web-bff\"");
        diagram.Should().NotContain("who");
        diagram.Should().Contain("acme.topic / SomeEvent".Split('/')[0].Trim());
        diagram.Should().Contain("my-sub");
    }

    [Fact]
    public void Labels_with_quotes_or_angle_brackets_cannot_break_the_diagram()
    {
        var group = new BusMapGroup(["a\"b<c>"], [], [new BusParticipant("x", null)], [], [], []);

        var diagram = MermaidDiagrams.Channel(group);

        diagram.Should().NotContain("a\"b").And.NotContain("<c>");
    }

    [Fact]
    public void Participants_are_capped_so_a_busy_channel_stays_readable()
    {
        var consumers = Enumerable.Range(0, 30).Select(i => new BusParticipant($"repo-{i}", null)).ToList();
        var group = new BusMapGroup(["t"], [], [], [], consumers, []);

        MermaidDiagrams.Channel(group).Split('\n').Count(l => l.Contains("-.->", StringComparison.Ordinal)).Should().Be(6);
    }

    [Fact]
    public void A_repo_with_no_links_has_no_content()
    {
        MermaidDiagrams.HasContent(new DependencyView("lonely", [], [], [], [])).Should().BeFalse();
    }

    [Fact]
    public void A_repo_with_several_deployments_draws_a_box_per_unit_with_its_own_channels()
    {
        var api = new DeploymentUnitFact("shop-api", "kubernetes", "service", "Shop.Api", "Shop.Api/Dockerfile", ["Shop.Api"]);
        var console = new DeploymentUnitFact("Shop.Console", "azure-container-instance", "job", "Shop.Console", "pipeline.yml", ["Shop.Console", "Shared"]);
        var detail = new RepoDetail(
            new RepoSummary("shop", null, null, null, [], 0, 0, 0),
            [],
            [new DeploymentUnitView(api, 0, 0, 0), new DeploymentUnitView(console, 0, 0, 0)],
            [], [],
            [new BusLinkFact("consumes", "orders.topic", "shop-sub", null, "Shop.Api/Handler.cs"),
             new BusLinkFact("publishes", "index.topic", null, null, "Shared/Publisher.cs")],
            [new ServiceLinkFact("Goals:Url", "http://goals", "goals-api", "Shop.Console/appsettings.json")]);
        var view = new DependencyView("shop", detail.ServiceLinks, [new InboundLink("web-bff", "Shop:Url", "https://gw/shop-api/api")], [], []);

        var diagram = MermaidDiagrams.Units(detail, view);

        diagram.Should().Contain("subgraph g1[\"shop\"]");
        diagram.Should().Contain("shop-api<br/>kubernetes - service").And.Contain("Shop.Console<br/>azure-container-instance - job");
        diagram.Should().Contain("class n0 kubernetes").And.Contain("class n1 aci");
        diagram.Should().Contain("-.->|\"shop-sub\"| n0");
        diagram.Should().Contain("n1 -.->|\"publishes\"|");
        diagram.Should().Contain("n1 -->|\"HTTP\"|");
        diagram.Should().Contain("-->|\"HTTP\"| n0");
    }

    private static RepoDetail WithStores()
    {
        var api = new DeploymentUnitFact("shop-api", "kubernetes", "service", "Api", "Api/Dockerfile", ["Api"]);
        var job = new DeploymentUnitFact("shop-job", "azure-container-instance", "job", "Job", "p.yml", ["Job"]);
        DbObjectUse Use(string type, string name, string op, params string[] units) => new(type, name, op, 1, "x.cs", units);
        return new RepoDetail(
            new RepoSummary("shop", null, null, null, [], 0, 0, 0),
            [],
            [new DeploymentUnitView(api, 0, 0, 0), new DeploymentUnitView(job, 0, 0, 0)],
            [],
            [Use("database", "acme-core", "connects", "shop-api"),
             Use("table", "account.Users", "read", "shop-api"),
             Use("elasticsearch", "acme-{0}-elastic", "connects", "shop-api"),
             Use("elasticsearch", "(elasticsearch client)", "use", "shop-api"),
             Use("index", "product-index", "use", "shop-api", "shop-job"),
             Use("cosmos-container", "docs", "use", "shop-job"),
             Use("redis", "(redis client)", "use")],
            [], []);
    }

    private static DependencyView NoDependencies() => new("shop", [], [], [], []);

    [Fact]
    public void Data_stores_are_drawn_against_the_units_that_use_them_and_unnamed_clients_are_dropped_when_a_name_is_known()
    {
        var diagram = MermaidDiagrams.Units(WithStores(), NoDependencies());

        diagram.Should().Contain("acme-core<br/>SQL database").And.Contain("acme-{0}-elastic<br/>Elasticsearch").And.Contain("product-index<br/>Elasticsearch");
        diagram.Should().Contain("docs<br/>Cosmos DB").And.Contain("Redis<br/>Redis");
        diagram.Should().NotContain("elasticsearch client");
        diagram.Should().NotContain("account.Users");
        diagram.Should().Contain("[(\"acme-core<br/>SQL database\")]");
        diagram.Should().Contain("class n2 store");
    }

    [Fact]
    public void Parts_switch_whole_kinds_of_connection_on_and_off()
    {
        var detail = WithStores();

        var onlyElastic = MermaidDiagrams.Units(detail, NoDependencies(), parts: DiagramParts.Elasticsearch);
        var withTables = MermaidDiagrams.Units(detail, NoDependencies(), parts: DiagramParts.SqlObjects);

        onlyElastic.Should().Contain("product-index").And.NotContain("acme-core").And.NotContain("docs<br/>");
        withTables.Should().Contain("account.Users").And.Contain("|\"read\"|").And.NotContain("product-index");
    }

    [Fact]
    public void A_repo_with_no_units_still_gets_its_data_stores_and_the_other_repos_on_a_channel()
    {
        var detail = WithStores() with
        {
            Units = [],
            BusLinks = [new BusLinkFact("publishes", "shop.topic", null, null, "a.cs")],
        };
        var channel = new BusMapGroup(["shop.topic"], [], [new BusParticipant("shop", null)], [], [new BusParticipant("other-api", "other-sub")], []);

        var diagram = MermaidDiagrams.Units(detail, new DependencyView("shop", [], [], [channel], []), parts: DiagramParts.Default | DiagramParts.BusPeers);

        diagram.Should().Contain("\"shop\"").And.Contain("other-api").And.Contain("other-sub").And.Contain("acme-core");
    }

    [Fact]
    public void A_message_type_is_an_edge_label_on_its_topic_and_not_a_box_of_its_own()
    {
        var detail = WithStores() with
        {
            Units = [],
            BusLinks = [new BusLinkFact("publishes", null, null, "SupplierDocumentsIndexedEvent", "a.cs")],
        };
        var channel = new BusMapGroup(
            ["acme.supplier-search.events"], ["SupplierDocumentsIndexedEvent"],
            [new BusParticipant("shop", null)], [], [new BusParticipant("other-api", "other-sub")], []);

        var diagram = MermaidDiagrams.Units(detail, new DependencyView("shop", [], [], [channel], []), parts: DiagramParts.Default | DiagramParts.BusPeers);

        diagram.Should().Contain("acme.supplier-search.events")
            .And.Contain("|\"publishes SupplierDocumentsIndexedEvent\"|")
            .And.Contain("|\"SupplierDocumentsIndexedEvent other-sub\"|");
        diagram.Split("SupplierDocumentsIndexedEvent\"[").Length.Should().Be(1);
    }

    [Fact]
    public void Other_repos_on_a_topic_show_only_when_asked_for()
    {
        var detail = WithStores() with { Units = [], BusLinks = [new BusLinkFact("publishes", "shop.topic", null, null, "a.cs")] };
        var channel = new BusMapGroup(["shop.topic"], [], [new BusParticipant("shop", null)], [], [new BusParticipant("other-api", "other-sub")], []);

        var diagram = MermaidDiagrams.Units(detail, new DependencyView("shop", [], [], [channel], []));

        diagram.Should().Contain("shop.topic").And.NotContain("other-api");
    }
}
