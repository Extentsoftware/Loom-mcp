using Loom.Mcp.Host.Docs;
using FluentAssertions;

namespace Loom.Mcp.Tests.Docs;

public class DocumentationTests
{
    [Fact]
    public void The_tool_reference_lists_every_tool_with_its_arguments_and_hides_injected_services()
    {
        var text = McpToolReference.ToMarkdown();

        text.Should().Contain("### `catalogue_get_repo`").And.Contain("### `catalogue_search`").And.Contain("### `catalogue_get_readme`");
        text.Should().Contain("| `full` | boolean | no |");
        text.Should().Contain("| `name` | string | yes |");
        text.Should().NotContain("cancellationToken").And.NotContain("| `catalogue` |").And.NotContain("| `briefs` |").And.NotContain("| `insights` |");
    }

    [Fact]
    public void The_mcp_documentation_fills_in_the_server_address_and_leaves_no_placeholders()
    {
        var text = DocumentLibrary.McpDocs("http://localhost:5180/");

        text.Should().Contain("http://localhost:5180/mcp").And.Contain("http://localhost:5180/health");
        text.Should().NotContain("{MCP_URL}").And.NotContain("{HEALTH_URL}").And.NotContain("{TOOL_REFERENCE}").And.NotContain("{CURSOR_INSTALL_URL}");
        // base64 of {"url":"http://localhost:5180/mcp"}
        text.Should().Contain("install-mcp?name=loom&config=eyJ1cmwiOiJodHRwOi8vbG9jYWxob3N0OjUxODAvbWNwIn0%3D");
    }

    [Fact]
    public void The_about_page_is_embedded()
    {
        DocumentLibrary.Read("About.md").Should().StartWith("# About Loom MCP");
    }
}
