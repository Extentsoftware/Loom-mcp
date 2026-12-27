using Loom.Mcp.Host.Rendering;
using FluentAssertions;

namespace Loom.Mcp.Tests.Rendering;

public class MarkdownRendererTests
{
    [Fact]
    public void Raw_html_is_not_passed_through()
    {
        var html = MarkdownRenderer.ToHtml("hello <script>alert(1)</script> <img src=x onerror=alert(1)>");

        html.Should().NotContain("<script>").And.NotContain("<img");
    }

    [Theory]
    [InlineData("[x](javascript:alert(1))")]
    [InlineData("[x](JaVaScRiPt:alert(1))")]
    [InlineData("[x](data:text/html;base64,AAAA)")]
    public void Unsafe_link_schemes_are_neutralised(string markdown)
    {
        var html = MarkdownRenderer.ToHtml(markdown);

        html.Should().NotContainEquivalentOf("javascript:").And.NotContainEquivalentOf("data:text");
        html.Should().Contain("href=\"#\"");
    }

    [Theory]
    [InlineData("[x](https://example.com/a)", "https://example.com/a")]
    [InlineData("[x](/repo/foo)", "/repo/foo")]
    [InlineData("[x](repo/foo?a=b:c)", "repo/foo?a=b:c")]
    [InlineData("[x](mailto:a@b.com)", "mailto:a@b.com")]
    public void Safe_links_are_kept(string markdown, string expected)
    {
        MarkdownRenderer.ToHtml(markdown).Should().Contain($"href=\"{expected}\"");
    }

    [Fact]
    public void Mermaid_fences_become_diagram_blocks()
    {
        var html = MarkdownRenderer.ToHtml("```mermaid\nflowchart LR\n  a --> b\n```");

        html.Should().Contain("class=\"mermaid\"").And.Contain("flowchart LR");
    }

    [Fact]
    public void Tables_are_rendered()
    {
        MarkdownRenderer.ToHtml("| a | b |\n|---|---|\n| 1 | 2 |").Should().Contain("<table>");
    }

    [Fact]
    public void Empty_input_gives_empty_output()
    {
        MarkdownRenderer.ToHtml(null).Should().BeEmpty();
        MarkdownRenderer.ToHtml("  ").Should().BeEmpty();
    }

    [Theory]
    [InlineData("![a](x){onerror=alert(1)}")]
    [InlineData("# Title {onmouseover=alert(1)}")]
    [InlineData("[a](https://example.org){onclick=alert(1)}")]
    public void Text_cannot_add_attributes_to_an_element(string markdown) =>
        System.Text.RegularExpressions.Regex.IsMatch(MarkdownRenderer.ToHtml(markdown), "<[^>]*\\son\\w+=").Should().BeFalse();
}
