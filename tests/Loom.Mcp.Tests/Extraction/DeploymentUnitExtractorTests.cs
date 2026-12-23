using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class DeploymentUnitExtractorTests
{
    private const string Deployment = "kind: Deployment\n";
    private const string Service = "kind: Service\n";
    private const string CronJob = "kind: CronJob\n";

    private const string SeederPipeline = """
        variables:
          - name: projectNamePath
            value: 'Shop.Search.Console'
        steps:
          - script: |
              az container create -g rg --name seeder --image x --restart-policy Never
        """;

    private static string Project(string name, params string[] references) =>
        $"<Project>{string.Concat(references.Select(r => $"<ItemGroup><ProjectReference Include=\"..\\{r}\\{r}.csproj\" /></ItemGroup>"))}</Project>";

    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "shop-search" };
        new DeploymentUnitExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    private static Dictionary<string, string> ThreeUnitRepo() => new()
    {
        ["Shop.Search.Api/Dockerfile"] = "FROM x",
        ["Shop.Search.Api/Shop.Search.Api.csproj"] = Project("x", "Shop.Search.Persistence"),
        ["Shop.Search.Api/charts/shop-search-api/Chart.yaml"] = "name: shop-search-api\nversion: v1\n",
        ["Shop.Search.Api/charts/shop-search-api/templates/deployment.yaml"] = Deployment,
        ["Shop.Search.Api/charts/shop-search-api/templates/service.yaml"] = Service,
        ["Shop.Search.Populator/Dockerfile"] = "FROM x",
        ["Shop.Search.Populator/charts/shop-search-populator/Chart.yaml"] = "name: shop-search-populator\n",
        ["Shop.Search.Populator/charts/shop-search-populator/templates/deployment.yaml"] = Deployment,
        ["Shop.Search.Console/Dockerfile"] = "FROM x",
        ["azure-pipeline-seeder.yml"] = SeederPipeline,
        ["Shop.Search.Persistence/Shop.Search.Persistence.csproj"] = "<Project/>",
    };

    [Fact]
    public void One_repo_with_three_deployables_yields_three_units_with_their_own_platform()
    {
        var units = Run(ThreeUnitRepo()).Units;

        units.Select(u => (u.Name, u.Platform, u.Workload)).Should().Equal(
            ("shop-search-api", "kubernetes", "service"),
            ("Shop.Search.Console", "azure-container-instance", "job"),
            ("shop-search-populator", "kubernetes", "worker"));
    }

    [Fact]
    public void A_cron_job_chart_is_a_cronjob()
    {
        var files = new Dictionary<string, string>
        {
            ["Job/Dockerfile"] = "FROM x",
            ["Job/charts/job/Chart.yaml"] = "name: job\n",
            ["Job/charts/job/templates/cron.yaml"] = CronJob,
        };

        Run(files).Units.Should().ContainSingle().Which.Workload.Should().Be("cronjob");
    }

    [Fact]
    public void A_dockerfile_with_no_proof_of_where_it_runs_stays_a_plain_container()
    {
        var files = new Dictionary<string, string> { ["Tool/Dockerfile"] = "FROM x" };

        Run(files).Units.Should().ContainSingle().Which.Platform.Should().Be("container");
    }

    [Fact]
    public void A_unit_owns_the_projects_it_references_so_shared_code_is_attributed_to_it()
    {
        var facts = Run(ThreeUnitRepo());

        facts.Units.Single(u => u.Name == "shop-search-api").ProjectRoots.Should().Contain(["Shop.Search.Api", "Shop.Search.Persistence"]);
        UnitAttribution.UnitsFor(facts.Units, "Shop.Search.Persistence/Repo.cs").Select(u => u.Name).Should().Equal("shop-search-api");
        UnitAttribution.UnitsFor(facts.Units, "Shop.Search.Populator/Worker.cs").Select(u => u.Name).Should().Equal("shop-search-populator");
        UnitAttribution.UnitsFor(facts.Units, "README.md").Should().BeEmpty();
    }

    [Fact]
    public void A_functions_host_json_is_a_function_unit()
    {
        var files = new Dictionary<string, string> { ["Fn/host.json"] = "{}" };

        Run(files).Units.Should().ContainSingle().Which.Platform.Should().Be("azure-function");
    }

    [Fact]
    public void Test_projects_are_not_units()
    {
        var files = new Dictionary<string, string> { ["Shop.Api.IntegrationTests/Dockerfile"] = "FROM x" };

        Run(files).Units.Should().BeEmpty();
    }
}
