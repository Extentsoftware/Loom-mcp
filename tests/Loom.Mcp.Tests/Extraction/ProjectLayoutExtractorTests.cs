using FluentAssertions;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using Xunit;

namespace Loom.Mcp.Tests.Extraction;

public sealed class ProjectLayoutExtractorTests
{
    private sealed class Files(Dictionary<string, string> files) : IRepoFiles
    {
        public IReadOnlyList<string> Paths { get; } = [.. files.Keys];

        public string? ReadText(string path) => files.GetValueOrDefault(path);
    }

    private static RepoFacts Extract(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "orders" };
        new ProjectLayoutExtractor().Extract(new Files(files), facts);
        return facts;
    }

    [Fact]
    public void Says_what_each_project_is_and_what_it_uses()
    {
        var facts = Extract(new()
        {
            ["src/Orders.Api/Orders.Api.csproj"] = """<Project Sdk="Microsoft.NET.Sdk.Web"><ItemGroup><ProjectReference Include="..\Orders.Core\Orders.Core.csproj" /></ItemGroup></Project>""",
            ["src/Orders.Core/Orders.Core.csproj"] = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><Description>Order rules.</Description></PropertyGroup></Project>""",
            ["web/package.json"] = """{ "name": "orders-ui", "dependencies": { "react": "^18.0.0" } }""",
            ["tests/Orders.Tests/Orders.Tests.csproj"] = """<Project Sdk="Microsoft.NET.Sdk" />""",
        });

        facts.Meta.Where(m => m.Kind == RepoMetaKinds.Project).Select(m => m.Value).Should().BeEquivalentTo(
            "Orders.Api: .NET web app; uses Orders.Core",
            "Orders.Core: .NET library. Order rules.",
            "orders-ui: React app");
    }

    [Fact]
    public void Counts_files_per_folder_and_looks_inside_src()
    {
        var facts = Extract(new()
        {
            ["src/Orders.Api/Program.cs"] = string.Empty,
            ["src/Orders.Api/Startup.cs"] = string.Empty,
            ["infra/main.bicep"] = string.Empty,
            [".github/workflows/ci.yml"] = string.Empty,
            ["README.md"] = string.Empty,
        });

        facts.Meta.Where(m => m.Kind == RepoMetaKinds.Folder).Select(m => (m.SourceFile, m.Value))
            .Should().Equal(("src/Orders.Api", "2 files"), ("infra", "1 files"));
    }

    [Fact]
    public void Ignores_project_files_it_cannot_parse()
    {
        var facts = Extract(new() { ["a/a.csproj"] = "<Project", ["b/package.json"] = "not json" });

        facts.Meta.Should().NotContain(m => m.Kind == RepoMetaKinds.Project);
    }
}
