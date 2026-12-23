using FluentAssertions;
using Loom.Mcp.Host.Tools;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Tests.Tools;

public sealed class UnknownArgumentGuardTests
{
    private static McpServerPrimitiveCollection<McpServerTool> Tools()
    {
        var tools = new McpServerPrimitiveCollection<McpServerTool>();
        tools.Add(McpServerTool.Create(typeof(DatabaseTools).GetMethod(nameof(DatabaseTools.FindDatabaseUsageAsync))!, target: null, new McpServerToolCreateOptions()));
        return tools;
    }

    private static CallToolRequestParams Call(string name, params string[] arguments) => new()
    {
        Name = name,
        Arguments = arguments.ToDictionary(a => a, _ => System.Text.Json.JsonSerializer.SerializeToElement("x")),
    };

    [Fact]
    public void An_argument_the_tool_does_not_have_is_rejected_and_the_valid_names_are_listed()
    {
        var result = UnknownArgumentGuard.Check(Tools(), Call("catalogue_find_database_usage", "table"));

        result.Should().NotBeNull();
        result!.IsError.Should().BeTrue();
        var text = result.Content.OfType<TextContentBlock>().Single().Text;
        text.Should().Contain("table").And.Contain("text").And.Contain("repo").And.Contain("limit");
    }

    [Fact]
    public void Known_arguments_pass_through()
    {
        UnknownArgumentGuard.Check(Tools(), Call("catalogue_find_database_usage", "text", "repo")).Should().BeNull();
    }

    [Fact]
    public void A_call_without_arguments_passes_through()
    {
        UnknownArgumentGuard.Check(Tools(), new CallToolRequestParams { Name = "catalogue_find_database_usage" }).Should().BeNull();
    }
}
