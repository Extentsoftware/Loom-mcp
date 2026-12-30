using Loom.Mcp.Core.Analysis;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class EstateAnalysisTests
{
    private static EstateData Estate() => new(
        ["opportunity-search", "opportunity-database-writer", "opportunities-manager-app-ui", "billing-api", "billing-worker", "lonely-lib"],
        [
            new EstateLink("opportunities-manager-app-ui", "opportunity-search", "SearchUrl", "appConfig.js"),
            new EstateLink("billing-worker", "billing-api", "BillingUrl", "appsettings.json"),
            new EstateLink("opportunity-search", "billing-api", "BillingUrl", "appsettings.json"),
        ],
        [
            new BusMapRow("opportunity-database-writer", "publishes", null, null, "OpportunityStored"),
            new BusMapRow("opportunity-database-writer", "configured", "opp.events", null, "OpportunityStored"),
            new BusMapRow("opportunity-search", "consumes", "opp.events", "search-sub", null),
        ],
        [
            new EstateDbUse("opportunity-database-writer", "table", "opp.Opportunities", "write"),
            new EstateDbUse("opportunity-search", "table", "opp.Opportunities", "read"),
            new EstateDbUse("billing-api", "table", "billing.Invoices", "write"),
        ],
        [new EstateEndpoint("billing-api", "external", "GET", "/api/invoices/{id}")]);

    [Fact]
    public void Repos_are_grouped_by_first_name_word_and_lonely_repos_are_ungrouped()
    {
        var systems = SystemGrouper.Group(Estate());

        systems.Select(s => s.Name).Should().Equal("billing", "opportunity", SystemGrouper.Other);
        systems.Single(s => s.Name == "opportunity").Repos.Should().Contain(["opportunity-search", "opportunities-manager-app-ui", "opportunity-database-writer"]);
        systems.Single(s => s.Name == "opportunity").DependsOn.Should().ContainSingle(e => e.ToSystem == "billing" && e.HttpLinks == 1);
    }

    [Fact]
    public void Impact_of_a_repo_lists_callers_message_consumers_and_second_hand_callers()
    {
        var impact = ImpactAnalyzer.Analyze(Estate(), "repo", "billing-api");
        impact.Direct.Select(d => d.Repo).Should().BeEquivalentTo("billing-worker", "opportunity-search");
        impact.Indirect.Select(d => d.Repo).Should().Equal("opportunities-manager-app-ui");

        var writer = ImpactAnalyzer.Analyze(Estate(), "repo", "opportunity-database-writer");
        writer.Direct.Should().Contain(i => i.Repo == "opportunity-search" && i.Relationship.Contains("message"))
            .And.Contain(i => i.Repo == "opportunity-search" && i.Relationship.Contains("writes"));
    }

    [Fact]
    public void Impact_of_a_table_topic_and_endpoint_name_the_repos_involved()
    {
        ImpactAnalyzer.Analyze(Estate(), "table", "Opportunities").Direct.Select(d => d.Repo).Should().BeEquivalentTo("opportunity-database-writer", "opportunity-search");
        ImpactAnalyzer.Analyze(Estate(), "topic", "opp.events").Direct.Should().Contain(i => i.Repo == "opportunity-search" && i.Relationship.StartsWith("consumes", StringComparison.Ordinal));
        ImpactAnalyzer.Analyze(Estate(), "message", "OpportunityStored").Direct.Should().Contain(i => i.Repo == "opportunity-database-writer");
        var endpoint = ImpactAnalyzer.Analyze(Estate(), "endpoint", "/api/invoices");
        endpoint.Direct.Should().ContainSingle(i => i.Repo == "billing-api");
        endpoint.Indirect.Select(i => i.Repo).Should().BeEquivalentTo("billing-worker", "opportunity-search");
        ImpactAnalyzer.Analyze(Estate(), "nonsense", "x").Notes.Should().NotBeEmpty();
    }

    [Fact]
    public void Flow_trace_follows_http_and_bus_hops_downstream_and_upstream()
    {
        var down = FlowTracer.Trace(Estate(), "opportunity-database-writer", 3, upstream: false);
        down.Should().ContainSingle(s => s.From == "opportunity-database-writer" && s.To == "opportunity-search" && s.Via == "Service Bus" && s.Depth == 1);
        down.Should().Contain(s => s.From == "opportunity-search" && s.To == "billing-api" && s.Via == "HTTP" && s.Depth == 2);

        var up = FlowTracer.Trace(Estate(), "billing-api", 2, upstream: true);
        up.Select(s => s.From).Should().Contain(["billing-worker", "opportunity-search", "opportunities-manager-app-ui"]);
    }

    [Fact]
    public void A_db_repo_belongs_to_the_system_it_serves()
    {
        SystemGrouper.SystemOf("db-shopfront-seeder").Should().Be("shopfront");
        SystemGrouper.SystemOf("acme-suppliersearch-api", new PlatformNaming(["acme"])).Should().Be("suppliersearch");
    }

    [Fact]
    public void Without_a_prefix_convention_the_first_word_is_the_system()
    {
        SystemGrouper.SystemOf("acme-suppliersearch-api").Should().Be("acme");
    }

    [Fact]
    public void Roles_and_gaps_say_what_they_went_on()
    {
        RepoRoleClassifier.Classify("db-billing", [], [], 0, 0, 0, 0, true).Label.Should().Be("Database schema");
        RepoRoleClassifier.Classify("suppliersourcingappui", [], [], 0, 0, 0, 0, false).Label.Should().Be("User interface");
        RepoRoleClassifier.Classify("x", ["kubernetes"], ["cronjob"], 0, 0, 0, 0, false).Label.Should().Be("Scheduled or one-off job");
        RepoRoleClassifier.Classify("x", [], [], 3, 0, 0, 0, false).Label.Should().Be("API (called from outside)");
        RepoRoleClassifier.Classify("x", [], [], 0, 0, 1, 2, false).Label.Should().Be("Background worker");

        RepoGapFinder.Find(false, 0, 0, 2, false, false, false).Should().HaveCount(3);
        RepoGapFinder.Find(true, 1, 3, 0, false, false, true).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, false, true, true)] // a deployed service with nothing found is worth a look
    [InlineData(false, false, false, false)] // database deployment, job or worker: no endpoints expected
    [InlineData(true, false, true, false)] // user interface
    [InlineData(false, true, true, false)] // database schema repo
    public void Missing_endpoints_are_a_gap_only_for_a_deployed_service(bool isUi, bool isSchemaOnly, bool deploysService, bool expected) =>
        RepoGapFinder.Find(true, 2, 0, 0, isUi, isSchemaOnly, deploysService)
            .Any(g => g.Contains("HTTP endpoints", StringComparison.Ordinal)).Should().Be(expected);

    [Theory]
    [InlineData("http://acme-admin-api-{0}:80", true)]
    [InlineData("https://{acmeApimHost}/acme-language-api", true)]
    [InlineData("https://api-eur.cognitive.microsofttranslator.com", false)]
    [InlineData("http://localhost:8086", false)]
    public void Only_urls_that_should_belong_to_a_repo_count_as_unmatched(string url, bool expected) =>
        ServiceUrl.ShouldMatchARepo(url, new PlatformNaming(["acme"])).Should().Be(expected);

    [Fact]
    public void A_dotted_host_only_counts_as_yours_when_it_carries_a_platform_prefix()
    {
        ServiceUrl.ShouldMatchARepo("https://acme-gateway.example.com/x").Should().BeFalse();
        ServiceUrl.ShouldMatchARepo("https://acme-gateway.example.com/x", PlatformNaming.Parse("acme; other")).Should().BeTrue();
    }
}
