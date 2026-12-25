using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class PeopleAndTestsTests
{
    [Fact]
    public void Test_files_are_recorded_under_the_name_of_what_they_test()
    {
        string[] paths = ["tests/A/OrderClientTests.cs", "tests/A/OrderClientIntegrationTests.cs", "web/orders.spec.ts", "src/Contest.cs", "tests/Fixture.cs", "bin/XTests.cs"];
        var facts = new RepoFacts { Name = "shop" };

        new TestFileExtractor().Extract(new FakeRepoFiles(paths.ToDictionary(p => p, _ => string.Empty)), facts);

        facts.Meta.Select(m => (m.Value, m.SourceFile)).Should().BeEquivalentTo(
            [("OrderClient", "tests/A/OrderClientTests.cs"), ("OrderClient", "tests/A/OrderClientIntegrationTests.cs"), ("orders", "web/orders.spec.ts")]);
    }

    [Fact]
    public void Impact_and_change_reports_name_owners_and_tests()
    {
        var data = new EstateData(
            ["billing", "shop"], [], [],
            [new EstateDbUse("shop", "table", "dbo.Orders", "write", "Orders.cs"), new EstateDbUse("billing", "table", "dbo.Orders", "read", "Data/Reader.cs")],
            [],
            Meta: [new("billing", new RepoMetaFact("owner", "@acme/billing", "CODEOWNERS")), new("billing", new RepoMetaFact("test", "Reader", "tests/ReaderTests.cs")), new("shop", new RepoMetaFact("test", "Orders", "tests/OrdersTests.cs"))]);

        var item = ImpactAnalyzer.Analyze(data, "repo", "shop").Direct.Should().ContainSingle().Which;
        var report = ChangeAnalyzer.Analyze(data, "shop", "diff --git a/Orders.cs b/Orders.cs\n--- a/Orders.cs\n+++ b/Orders.cs\n@@ -1 +1 @@\n-a\n+b\n");

        item.Owners.Should().Be("@acme/billing");
        item.Tests.Should().Be("tests/ReaderTests.cs");
        report.TestsToRun.Should().Equal("tests/OrdersTests.cs");
        report.Findings.Should().ContainSingle().Which.Affected.Single().Owners.Should().Be("@acme/billing");
        ImpactAnalyzer.Analyze(data, "table", "dbo.Orders").Notes.Should().Contain("No CODEOWNERS owner is recorded for shop.");
    }
}
