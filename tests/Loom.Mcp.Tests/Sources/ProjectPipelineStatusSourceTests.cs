using System.Net;
using System.Text;
using System.Text.Json;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Sources;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Loom.Mcp.Tests.Sources;

/// <summary>Two projects and a real catalogue: portal (billing) calls goals-api (shop), and both have a "templates" repo.</summary>
public sealed class ProjectPipelineStatusSourceTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "loom-pipes-" + Guid.NewGuid().ToString("N") + ".db");
    private readonly CatalogueOptions _options = new()
    {
        AzureDevOps = new AzureDevOpsOptions { Organization = "o", Pat = "p", Stages = ["DEV", "UAT"] },
        Sources = new()
        {
            ["shop"] = new() { Type = "AzureDevOps", Project = "shop" },
            ["billing"] = new() { Type = "AzureDevOps", Project = "billing", EnvironmentStages = new() { ["sandbox"] = "UAT" } },
        },
    };

    private readonly HashSet<string> _refused = [];
    private SqliteCatalogueReader _catalogue = null!;

    public async ValueTask InitializeAsync()
    {
        _options.DatabasePath = _path;
        var connections = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(_options));
        await connections.InitialiseAsync(TestContext.Current.CancellationToken);
        var portal = new RepoFacts { Name = "portal", SourceId = "billing" };
        portal.ServiceLinks.Add(new ServiceLinkFact("Goals:Url", "http://goals-api/api", "goals-api", "appsettings.json"));
        var repos = new List<RepoFacts>
        {
            portal,
            new() { Name = "goals-api", SourceId = "shop" },
            new() { Name = "templates@billing", SourceId = "billing" },
            new() { Name = "templates@shop", SourceId = "shop" },
        };
        await new SqliteCatalogueWriter(connections).SaveAsync(new ScanResult(repos, []), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        _catalogue = new SqliteCatalogueReader(connections);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    // Each project has one environment with one successful deployment of each of its repos.
    private sealed class AzureDevOps(HashSet<string> refused) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            var project = request.RequestUri.Segments[2].Trim('/');
            if (refused.Contains(project))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            }

            string[] repos = project == "shop" ? ["goals-api", "templates"] : ["portal", "templates"];
            static string List(IEnumerable<object> items) => JsonSerializer.Serialize(new { value = items });
            var body = url.Contains("environmentdeploymentrecords", StringComparison.Ordinal)
                ? List(repos.Select((_, i) => new { definition = new { name = "deploy" }, owner = new { id = i + 1 }, result = "succeeded", finishTime = $"2026-02-0{i + 1}T10:00:00Z" }))
                : url.Contains("/environments?", StringComparison.Ordinal)
                    ? List([new { id = 1, name = project == "shop" ? "goals-uat" : "sandbox" }])
                    : url.Contains("buildIds=", StringComparison.Ordinal)
                        ? List(repos.Select((r, i) => new { id = i + 1, buildNumber = $"{project}.{i + 1}", repository = new { name = r } }))
                        : """{"value":[],"id":"x"}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private ProjectPipelineStatusSource Source()
    {
        var http = new HttpClient(new AzureDevOps(_refused));
        return new ProjectPipelineStatusSource(Microsoft.Extensions.Options.Options.Create(_options), _catalogue,
            o => new AzureDevOpsPipelineStatusSource(http, Microsoft.Extensions.Options.Options.Create(o), NullLogger<AzureDevOpsPipelineStatusSource>.Instance));
    }

    [Fact]
    public async Task Reads_every_project_and_names_repos_as_the_catalogue_does()
    {
        var snapshot = await Source().GetAsync(TestContext.Current.CancellationToken);

        snapshot.Error.Should().BeNull();
        snapshot.Records.Select(r => (r.Repo, r.Stage)).Should().BeEquivalentTo(
            [("goals-api", "UAT"), ("templates@shop", "UAT"), ("portal", "UAT"), ("templates@billing", "UAT")]);
    }

    [Fact]
    public async Task A_promotion_check_sees_a_dependency_deployed_by_the_other_project()
    {
        var view = await new PipelineInsights(Source(), _catalogue).PromotionAsync("portal", "UAT", TestContext.Current.CancellationToken);

        view.Readiness!.Items.Should().ContainSingle(i => i.Role == "dependency").Which.Should().BeEquivalentTo(new { Repo = "goals-api", Status = "ready", ToBuild = "shop.1" }, o => o.ExcludingMissingMembers());
    }

    [Fact]
    public async Task A_project_that_cannot_be_read_leaves_its_repos_unknown_and_says_why()
    {
        _refused.Add("shop");

        var view = await new PipelineInsights(Source(), _catalogue).PromotionAsync("portal", "UAT", TestContext.Current.CancellationToken);

        view.Readiness!.Items.Single(i => i.Repo == "goals-api").Status.Should().Be("unknown");
        view.Readiness.Verdict.Should().NotBe("ready");
        view.Readiness.Notes[0].Should().Contain("shop").And.Contain("Environments and Build");
    }

    [Fact]
    public async Task When_no_project_can_be_read_that_is_the_error()
    {
        _refused.UnionWith(["shop", "billing"]);

        var snapshot = await Source().GetAsync(TestContext.Current.CancellationToken);

        snapshot.Error.Should().Contain("shop").And.Contain("billing");
    }

    [Fact]
    public async Task With_no_azure_devops_source_it_says_so()
    {
        _options.Sources = new() { ["mine"] = new() { Type = "GitHub", Owner = "me" } };

        var snapshot = await Source().GetAsync(TestContext.Current.CancellationToken);

        snapshot.Error.Should().Contain("No Azure DevOps source");
    }
}
