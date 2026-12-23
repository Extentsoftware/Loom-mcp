using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class ReadmeExtractorTests
{
    [Fact]
    public void Summarises_title_and_first_paragraph_skipping_badges()
    {
        var facts = new RepoFacts { Name = "goals-api" };
        var files = new FakeRepoFiles(new Dictionary<string, string>
        {
            ["README.md"] = "# Goals API\n\n[![Build](x.svg)](y)\n\nManages compliance goals for suppliers and organisations.\n\n## Build\n",
        });

        new ReadmeExtractor().Extract(files, facts);

        facts.ReadmeSummary.Should().Be("Goals API - Manages compliance goals for suppliers and organisations.");
        facts.ReadmeText.Should().Contain("## Build");
    }

    [Fact]
    public void Prefers_the_shallowest_readme()
    {
        var facts = new RepoFacts { Name = "x" };
        var files = new FakeRepoFiles(new Dictionary<string, string>
        {
            ["src/Deep/README.md"] = "# Deep\n\nThis is the nested readme text for a project.",
            ["readme.md"] = "# Root\n\nThis is the root readme text for the repo.",
        });

        new ReadmeExtractor().Extract(files, facts);

        facts.ReadmeSummary.Should().StartWith("Root");
    }

    [Fact]
    public void Leaves_summary_empty_when_there_is_no_readme()
    {
        var facts = new RepoFacts { Name = "x" };

        new ReadmeExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string>()), facts);

        facts.ReadmeSummary.Should().BeNull();
    }
}
