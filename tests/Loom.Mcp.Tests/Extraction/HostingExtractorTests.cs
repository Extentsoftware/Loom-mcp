using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class HostingExtractorTests
{
    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "x" };
        new HostingExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void Detects_dockerfile_kubernetes_helm_and_pipeline()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Dockerfile"] = "FROM mcr.microsoft.com/dotnet/aspnet:10.0",
            ["deploy/app.yaml"] = "apiVersion: apps/v1\nkind: Deployment\n---\napiVersion: v1\nkind: Service\n",
            ["chart/Chart.yaml"] = "name: x",
            ["azure-pipelines.yml"] = "trigger: none",
        });

        facts.Hosting.Select(h => h.Kind).Should().BeEquivalentTo("container-image", "kubernetes", "helm-chart", "azure-pipeline", "service-name");
        facts.Hosting.Single(h => h.Kind == "kubernetes").Evidence.Should().Be("deploy/app.yaml (Deployment, Service)");
    }

    [Fact]
    public void Detects_azure_function_from_project_package()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Fn/Fn.csproj"] = "<PackageReference Include=\"Microsoft.Azure.Functions.Worker\" Version=\"2.0.0\" />",
            ["Fn/host.json"] = "{}",
        });

        facts.Hosting.Should().ContainSingle(h => h.Kind == "azure-function" && h.Evidence == "Fn/Fn.csproj");
    }

    [Fact]
    public void Detects_container_app_in_bicep_and_pipeline()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["infra/main.bicep"] = "resource app 'Microsoft.App/containerApps@2024-03-01' = {}",
            ["pipelines/deploy.yml"] = "- script: az containerapp update --name x",
        });

        facts.Hosting.Where(h => h.Kind == "azure-container-app").Select(h => h.Evidence)
            .Should().BeEquivalentTo("infra/main.bicep", "pipelines/deploy.yml");
    }

    [Fact]
    public void Reads_the_helm_chart_name_as_the_in_cluster_service_name()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Api/charts/acme-language-api/Chart.yaml"] = "apiVersion: v1\nname: acme-language-api\nversion: 1.0.0\n",
        });

        facts.Hosting.Should().Contain(new HostingFact("service-name", "acme-language-api"));
    }

    [Fact]
    public void Ignores_build_output()
    {
        var facts = Run(new Dictionary<string, string> { ["bin/Debug/Dockerfile"] = "FROM x" });

        facts.Hosting.Should().BeEmpty();
    }
}
