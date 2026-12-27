using FluentAssertions;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using Xunit;

namespace Loom.Mcp.Tests.Extraction;

public sealed class ReadmeSummaryTests
{
    private sealed class Readme(string text) : IRepoFiles
    {
        public IReadOnlyList<string> Paths { get; } = ["README.md"];

        public string? ReadText(string path) => text;
    }

    [Fact]
    public void A_line_inside_a_code_block_is_not_the_summary()
    {
        var facts = new RepoFacts { Name = "orders" };

        new ReadmeExtractor().Extract(new Readme("# Orders API\n\n```bash\ndotnet run --project src/Orders.Api\n```\n"), facts);

        facts.ReadmeSummary.Should().Be("Orders API");
    }
}
