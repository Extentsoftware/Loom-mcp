using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class RunFactsAndOwnershipTests
{
    [Fact]
    public void Reads_owners_from_codeowners_and_ignores_comments_and_paths()
    {
        var facts = new RepoFacts { Name = "x" };
        var files = new FakeRepoFiles(new Dictionary<string, string> { [".github/CODEOWNERS"] = "# owners\n* @org/platform-team dev@example.com\n/docs/ @org/docs" });

        new OwnershipExtractor().Extract(files, facts);

        facts.Meta.Where(m => m.Kind == "owner").Select(m => m.Value).Should().BeEquivalentTo("@org/platform-team", "dev@example.com", "@org/docs");
    }

    [Fact]
    public void Collects_commands_ports_config_section_names_pipeline_and_sonar_key_but_no_values()
    {
        var facts = new RepoFacts { Name = "x" };
        var files = new FakeRepoFiles(new Dictionary<string, string>
        {
            ["README.md"] = "# X\n\n## Run\n\n```bash\n$ dotnet run --project src/X.Api\nnpm install\ncurl http://x\n```\n",
            ["src/X.Api/Dockerfile"] = "FROM x\nEXPOSE 8080\n",
            ["src/X.Api/Properties/launchSettings.json"] = "{\"profiles\":{\"p\":{\"applicationUrl\":\"http://localhost:5001\"}}}",
            ["src/X.Api/appsettings.json"] = "{\"Logging\":{},\"ConnectionStrings\":{\"Db\":\"Server=secret\"},\"BillingApi\":{\"Url\":\"http://b\"}}",
            ["azure-pipelines.yml"] = "steps:\n- task: SonarCloudPrepare@3\n  inputs:\n    cliProjectKey: 'acme_x'\n",
        });

        new RunFactsExtractor().Extract(files, facts);

        facts.Meta.Where(m => m.Kind == "command").Select(m => m.Value).Should().Equal("dotnet run --project src/X.Api", "npm install");
        facts.Meta.Where(m => m.Kind == "port").Select(m => m.Value).Should().BeEquivalentTo("EXPOSE 8080", "http://localhost:5001 (launchSettings, local development only)");
        facts.Meta.Where(m => m.Kind == "config").Select(m => m.Value).Should().BeEquivalentTo("ConnectionStrings", "BillingApi");
        facts.Meta.Should().Contain(m => m.Kind == "pipeline" && m.Value == "azure-pipelines.yml").And.Contain(m => m.Kind == "sonar" && m.Value == "acme_x");
        facts.Meta.Select(m => m.Value).Should().NotContain(v => v.Contains("secret", StringComparison.Ordinal));
    }
}
