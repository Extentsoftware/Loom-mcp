using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class ChangeAnalyzerTests
{
    private static readonly EstateData Data = new(
        ["billing", "shop"],
        [new EstateLink("shop", "billing", "Billing:BaseUrl", "appsettings.json", 3, LinkResolution.ServiceName)],
        [new BusMapRow("shop", "publishes", null, null, "Acme.OrderPlaced", "Publisher.cs"), new BusMapRow("billing", "consumes", null, null, "Acme.OrderPlaced", "Consumer.cs")],
        [new EstateDbUse("shop", "table", "dbo.Orders", "write", "Data/Orders.cs"), new EstateDbUse("billing", "table", "dbo.Orders", "read", "Read.cs")],
        [new EstateEndpoint("shop", "internal", "GET", "/orders", "OrdersController.cs")],
        ClientCalls: [new("billing", new ClientCallFact("ShopClient", "GET", "orders", "Shop", "Client.cs", 9, null, "shop", "/orders", "OrdersController.cs:4", LinkResolution.Certain))],
        MessageFields: [new("shop", new MessageFieldFact("Acme.OrderPlaced", "Total", "int", true, "OrderPlaced.cs", 3))]);

    private static string Diff(string file, string body) => $"diff --git a/{file} b/{file}\n--- a/{file}\n+++ b/{file}\n@@ -1,2 +1,2 @@\n{body}\n";

    [Fact]
    public void A_removed_route_names_its_callers_and_says_to_move_them_first()
    {
        var report = ChangeAnalyzer.Analyze(Data, "shop", Diff("OrdersController.cs", "-    [HttpGet(\"orders\")]\n+    [HttpGet(\"order-list\")]"));

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.Risk.Should().Be(ChangeAnalyzer.Breaking);
        finding.Affected.Should().ContainSingle().Which.Evidence.Should().Be("Client.cs:9");
        report.Rollout[0].Should().Contain("billing");
    }

    [Fact]
    public void A_removed_message_field_reaches_the_consumer()
    {
        var report = ChangeAnalyzer.Analyze(Data, "shop", Diff("OrderPlaced.cs", "-    public int Total { get; init; }"));

        report.Findings.Should().ContainSingle(f => f.What == "OrderPlaced: removed or renamed Total").Which.Affected.Should().ContainSingle(a => a.Repo == "billing");
    }

    [Fact]
    public void Tables_settings_and_publishers_are_followed_and_unknown_files_are_listed()
    {
        var diff = Diff("Data/Orders.cs", "-var a = 1;\n+var a = 2;") + Diff("appsettings.json", "-  \"BaseUrl\": \"http://billing\"")
            + Diff("Publisher.cs", "+// x") + Diff("Migrations/7.sql", "+ALTER TABLE [dbo].[Orders] DROP COLUMN Total") + Diff("Helpers.cs", "+// y");

        var report = ChangeAnalyzer.Analyze(Data, "shop", diff);

        report.Findings.Select(f => f.What).Should().Contain("dbo.Orders, or code that changes it, changed", "dbo.Orders: something is dropped or renamed", "The publisher of Acme.OrderPlaced changed");
        report.Findings.Should().Contain(f => f.File == "appsettings.json");
        report.FilesNotCovered.Should().Equal("Helpers.cs");
    }

    [Theory]
    [InlineData("-public record OrderPlaced(int Total);\n+public record OrderPlaced(int Total, int? Extra = null);")]
    [InlineData("-    int Total);\n+    int Total,\n+    int? Extra = null);")]
    [InlineData("-namespace Acme;\n-    public int Total { get; init; }\n+namespace Acme;\n+public int Total { get; init; }")]
    public void A_field_that_is_only_moved_or_added_to_is_not_breaking(string body) =>
        ChangeAnalyzer.Analyze(Data, "shop", Diff("OrderPlaced.cs", body)).Findings.Should().NotContain(f => f.Risk == ChangeAnalyzer.Breaking);

    [Theory]
    [InlineData("-namespace Acme.Old;\n+namespace Acme.New;", "OrderPlaced: its namespace changed, so MassTransit sees a different message")]
    [InlineData("-public record OrderPlaced\n+public record OrderMade", "OrderPlaced: the type was renamed or removed")]
    [InlineData("-    public int Total { get; init; }\n+    public long Total { get; init; }", "OrderPlaced: changed the type of Total")]
    public void Renames_and_type_changes_are_breaking(string body, string what) =>
        ChangeAnalyzer.Analyze(Data, "shop", Diff("OrderPlaced.cs", body)).Findings.Should().ContainSingle(f => f.What == what && f.Risk == ChangeAnalyzer.Breaking);

    [Fact]
    public void A_field_name_shared_by_two_types_names_both()
    {
        var data = Data with { MessageFields = [.. Data.MessageFields, new("shop", new MessageFieldFact("Acme.OrderPaid", "Total", "int", true, "OrderPlaced.cs", 9))] };

        ChangeAnalyzer.Analyze(data, "shop", Diff("OrderPlaced.cs", "-    int Total,")).Findings.Should().Contain(f => f.What == "OrderPlaced or OrderPaid: removed or renamed Total");
    }

    [Theory]
    [InlineData("+DROP TABLE Orders", true)]
    [InlineData("+Delete.Table(\"Orders\");", true)]
    [InlineData("+Rename.Table(\"Orders\").To(\"Sales\");", true)]
    [InlineData("+EXEC sp_rename 'dbo.Orders', 'Sales'", true)]
    [InlineData("+Delete.Column(\"Total\").FromTable(\"Orders\");", true)]
    [InlineData("+ALTER TABLE dbo.Orders\n+    DROP COLUMN Total", true)]
    [InlineData("+ALTER TABLE dbo.Orders ADD Note nvarchar(50) NULL", false)]
    [InlineData("+CREATE OR ALTER PROCEDURE dbo.Orders AS SELECT 1", false)]
    [InlineData("+Create.Table(\"Orders\")\n+Delete.Table(\"Orders\");", false)]
    public void Only_taking_something_away_from_the_schema_is_breaking(string body, bool breaking)
    {
        var finding = ChangeAnalyzer.Analyze(Data, "shop", Diff("Migrations/7.cs", body)).Findings.Should().ContainSingle().Which;

        finding.Risk.Should().Be(breaking ? ChangeAnalyzer.Breaking : ChangeAnalyzer.Review);
    }

    [Theory]
    [InlineData("shop", "not a diff", "No files found")]
    [InlineData("nope", "", "No repo named")]
    public void Says_why_there_is_nothing_to_report(string repo, string diff, string note) =>
        ChangeAnalyzer.Analyze(Data, repo, diff).Notes.Should().ContainSingle().Which.Should().StartWith(note);

    [Fact]
    public void Reads_renames_new_files_and_lines_that_look_like_headers()
    {
        var files = DiffParser.Parse("diff --git a/old.cs b/new.cs\nsimilarity index 100%\nrename from old.cs\nrename to new.cs\n"
            + "diff --git a/n.sql b/n.sql\nnew file mode 100644\n--- /dev/null\n+++ b/n.sql\n@@ -0,0 +1 @@\n+++ not a header\n");

        files.Select(f => f.Path).Should().Equal("old.cs", "n.sql");
        files[1].Added.Should().Equal("++ not a header");
    }
}
