using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Persistence.Views;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class LinkEvidenceTests
{
    private static ServiceLinkFact Resolved(string key, string url, params string[] others)
    {
        List<RepoFacts> repos = [new RepoFacts { Name = "seeder" }, .. others.Select(n => new RepoFacts { Name = n })];
        repos[0].ServiceLinks.Add(new ServiceLinkFact(key, url, null, "appsettings.json", 3));
        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));
        return repos[0].ServiceLinks[0];
    }

    [Theory]
    [InlineData("Downstream:BaseUrl", "https://goals-api.example.com", LinkResolution.HostName)]
    [InlineData("GoalsApi:BaseUrl", "http://localhost:8080", LinkResolution.SectionName)]
    public void A_match_on_naming_is_only_probable(string key, string url, string how)
    {
        var link = Resolved(key, url, "goals-api");

        link.ResolvedBy.Should().Be(how);
        link.Confidence.Should().Be(LinkResolution.Probable);
        link.Candidates.Should().BeNull();
    }

    [Fact]
    public void Repos_that_all_fit_are_named_instead_of_picking_one()
    {
        var link = Resolved("Supplier:BaseUrl", "http://localhost:1", "supplier-sync-api", "supplier-search-api");

        link.TargetRepo.Should().BeNull();
        link.Confidence.Should().BeNull();
        link.Candidates.Should().Be("supplier-search-api, supplier-sync-api");

        var data = new EstateData(["supplier-sync-api"], [new EstateLink("seeder", null, link.ConfigKey, link.SourceFile, link.Line, null, link.Candidates)], [], [], [], []);
        ImpactAnalyzer.Analyze(data, "repo", "supplier-sync-api").Notes
            .Should().Contain(n => n.StartsWith("seeder may call it: Supplier:BaseUrl at appsettings.json:3", StringComparison.Ordinal));
    }

    [Fact]
    public void Picking_the_nearest_of_two_services_with_one_name_is_not_proof()
    {
        List<RepoFacts> repos = [new RepoFacts { Name = "one:web", SourceId = "one" }, new RepoFacts { Name = "one:billing", SourceId = "one" }, new RepoFacts { Name = "two:billing-copy", SourceId = "two" }];
        repos[1].Hosting.Add(new HostingFact("service-name", "billing-api"));
        repos[2].Hosting.Add(new HostingFact("service-name", "billing-api"));
        repos[0].ServiceLinks.Add(new ServiceLinkFact("Billing:BaseUrl", "http://billing-api", null, "appsettings.json"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().Be("one:billing");
        repos[0].ServiceLinks[0].Confidence.Should().Be(LinkResolution.Probable);
    }

    [Fact]
    public void A_channel_or_table_tied_together_by_name_is_only_probable()
    {
        var data = new EstateData(
            ["a", "b"], [],
            [new BusMapRow("a", "configured", "orders", null, null, "appsettings.json"), new BusMapRow("a", "publishes", null, null, "Other", "A.cs"), new BusMapRow("b", "consumes", "orders", "s", null, "B.cs")],
            [new EstateDbUse("a", "table", "dbo.Users", "write", "A.cs"), new EstateDbUse("b", "table", "dbo.Users", "read", "B.cs")],
            []);

        ImpactAnalyzer.Analyze(data, "repo", "a").Direct.Should().NotBeEmpty().And.OnlyContain(i => i.Confidence == LinkResolution.Probable);
        FlowTracer.Trace(data, "a", 1, false).Should().NotBeEmpty().And.OnlyContain(s => s.Probable);
    }

    [Fact]
    public void Commented_out_code_is_not_read_as_a_publisher_or_a_table()
    {
        var files = new FakeRepoFiles(new Dictionary<string, string> { ["Job.cs"] = "// await bus.Publish<OrderPlaced>(x);\n// ported from System.Web\nclass Job { }" });
        var facts = new RepoFacts { Name = "jobs" };

        new ServiceBusExtractor().Extract(files, facts);
        new DbAccessExtractor().Extract(files, facts);

        facts.BusLinks.Should().BeEmpty();
        facts.DbAccess.Should().BeEmpty();
    }

    [Fact]
    public void A_shortened_list_of_notes_says_how_many_were_left_out()
    {
        var links = Enumerable.Range(1, 7).Select(i => new EstateLink($"web{i}", null, "X:BaseUrl", "appsettings.json", i, Candidates: "api, api-two")).ToList();

        ImpactAnalyzer.Analyze(new EstateData(["api"], links, [], [], []), "repo", "api").Notes
            .Should().Contain("2 more like the above are not shown.");
    }

    [Fact]
    public void Settings_values_carry_their_line()
    {
        var files = new FakeRepoFiles(new Dictionary<string, string> { ["appsettings.json"] = "{\n  // comment\n  \"List\": [ 1, { \"a\": \"x\" } ],\n  \"Goals\": {\n    \"BaseUrl\": \"http://goals-api\"\n  }\n}" });
        var facts = new RepoFacts { Name = "seeder" };

        new AppSettingsExtractor().Extract(files, facts);

        facts.ServiceLinks.Should().ContainSingle().Which.Line.Should().Be(5);
    }

    [Fact]
    public void Impact_and_flow_say_where_each_link_was_read_and_how_far_to_trust_it()
    {
        var data = new EstateData(
            ["api", "web"],
            [new EstateLink("web", "api", "Api:BaseUrl", "appsettings.json", 4, LinkResolution.SectionName)],
            [], [], [], []);

        var item = ImpactAnalyzer.Analyze(data, "repo", "api").Direct.Should().ContainSingle().Which;
        var step = FlowTracer.Trace(data, "web", 1, false).Should().ContainSingle().Which;

        item.Confidence.Should().Be(LinkResolution.Probable);
        item.Evidence.Should().Be("appsettings.json:4 (matched by section name)");
        step.Probable.Should().BeTrue();
        step.Evidence.Should().Be(item.Evidence);
    }

    [Fact]
    public void Coverage_says_how_old_the_scan_is_and_what_it_missed()
    {
        var finished = new DateTimeOffset(2026, 3, 1, 6, 0, 0, TimeSpan.Zero);
        var status = new ScanStatus(finished.ToString("O"), finished.ToString("O"), 10, 1, "[{\"Repo\":\"billing\",\"Error\":\"timeout\"}]");

        var notes = CoverageNotes.For(status, finished.AddDays(5));

        notes.Should().HaveCount(3);
        notes[0].Should().Contain("10 repo(s)").And.Contain("2026-03-01 06:00 UTC");
        notes[1].Should().Contain("5 days old");
        notes[2].Should().Contain("billing");
        var estate = new EstateData([], [new EstateLink("web", null, "X:BaseUrl", "appsettings.json")], [], [], []);
        CoverageNotes.For(status, estate, finished).Should().Contain(n => n.StartsWith("Across the catalogue 1 configured URL(s)", StringComparison.Ordinal));
        CoverageNotes.For(status with { FinishedAt = null }, finished).Should().ContainSingle().Which.Should().Contain("Nothing has been scanned");
    }
}
