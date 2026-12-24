using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class AppAndModelLinkTests
{
    private const string MauiProject = """<Project><PropertyGroup><TargetFrameworks>net10.0-android</TargetFrameworks><UseMaui>true</UseMaui></PropertyGroup><ItemGroup><ProjectReference Include="..\Shop.Client\Shop.Client.csproj" /><ProjectReference Include="..\Shop.AI\Shop.AI.csproj" /></ItemGroup></Project>""";

    private const string WebProject = """<Project Sdk="Microsoft.NET.Sdk.Web"><ItemGroup><ProjectReference Include="..\Shop.AI\Shop.AI.csproj" /></ItemGroup></Project>""";

    private static Dictionary<string, string> Repo() => new()
    {
        ["src/Shop.App/Shop.App.csproj"] = MauiProject,
        ["src/Shop.Web/Shop.Web.csproj"] = WebProject,
        ["src/Shop.Web/Dockerfile"] = "FROM x",
        ["src/Shop.Web/Startup.cs"] = """services.AddModel(config); endpoints.MapHub<ChatHub>("/chatHub");""",
        ["src/Shop.Client/Shop.Client.csproj"] = "<Project />",
        ["src/Shop.Client/Api.cs"] = """var url = $"{baseUrl}/api/v1/orders";""",
        ["src/Shop.App/Chat.cs"] = """var hub = new HubConnectionBuilder().WithUrl($"{baseUrl}/chatHub").Build();""",
        ["src/Shop.AI/Shop.AI.csproj"] = "<Project />",
        ["src/Shop.AI/Setup.cs"] = "public static IServiceCollection AddModel(this IServiceCollection s) { var c = new OpenAIClient(key); return s; }",
        ["charts/shop/Chart.yaml"] = "name: shop",
        ["charts/shop/values.yaml"] = "image:\n  repository: acme/shopweb\n",
        ["charts/shop/templates/d.yaml"] = "kind: Deployment\n---\nkind: Service\n",
        ["charts/mail/Chart.yaml"] = "name: mail",
        ["charts/mail/values.yaml"] = "image:\n  repository: acme/mailserver\n",
    };

    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "shop" };
        var repo = new FakeRepoFiles(files);
        new DeploymentUnitExtractor().Extract(repo, facts);
        facts.Endpoints.Add(new EndpointFact("external", "GET", "/api/v1/orders", "src/Shop.Web/Startup.cs"));
        new ContainerLinkExtractor().Extract(repo, facts);
        return facts;
    }

    [Fact]
    public void Charts_side_by_side_are_separate_deployments_and_one_takes_the_image_it_names()
    {
        var facts = Run(Repo());

        facts.Units.Select(u => (u.Name, u.Platform, u.Workload)).Should().BeEquivalentTo(
            [("mail", "kubernetes", "workload"), ("Shop.Web", "kubernetes", "service"), ("Shop.App", "maui", "android app")]);
    }

    [Fact]
    public void A_maui_app_links_to_the_web_api_and_only_the_unit_that_registers_the_model_uses_it()
    {
        var facts = Run(Repo());

        facts.UnitLinks.Select(l => (l.From, l.To, l.Protocol)).Should().BeEquivalentTo(
            [("Shop.App", "Shop.Web", "HTTP"), ("Shop.App", "Shop.Web", "SignalR"), ("Shop.Web", "OpenAI", "LLM API")]);
    }
}
