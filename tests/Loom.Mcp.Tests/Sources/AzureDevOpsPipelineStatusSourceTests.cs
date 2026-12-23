using System.Net;
using System.Text;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Tests.Sources;

public class AzureDevOpsPipelineStatusSourceTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Canned(HttpRequestMessage request)
    {
        var url = request.RequestUri!.ToString();
        if (url.Contains("environmentdeploymentrecords", StringComparison.Ordinal))
        {
            return Json("""
                {"value":[
                  {"definition":{"name":"goals-deploy"},"owner":{"id":77,"_links":{"web":{"href":"https://dev.azure.com/o/p/_build/results?buildId=77"}}},"result":"succeeded","finishTime":"2026-02-01T10:00:00Z"},
                  {"definition":{"name":"goals-deploy"},"owner":{"id":99},"result":"","startTime":"2026-02-02T10:00:00Z"}
                ]}
                """);
        }

        if (url.Contains("/environments?", StringComparison.Ordinal))
        {
            return Json("""{"value":[{"id":5,"name":"goals-uat"},{"id":6,"name":"sandbox"}]}""");
        }

        return Json("""{"value":[{"id":77,"buildNumber":"1.0.77","sourceVersion":"abc123","sourceBranch":"refs/heads/main","repository":{"name":"goals-api"}}]}""");
    }

    private static AzureDevOpsPipelineStatusSource Source(Handler handler) =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { Source = "AzureDevOps", AzureDevOps = new AzureDevOpsOptions { Organization = "o", Project = "p", Stages = ["DEV", "UAT", "ALT", "PDN"] } }),
            NullLogger<AzureDevOpsPipelineStatusSource>.Instance);

    [Fact]
    public async Task Reads_environments_deployments_and_builds_into_records_by_stage()
    {
        using var source = Source(new Handler(Canned));

        var snapshot = await source.GetAsync(CancellationToken.None);

        snapshot.Error.Should().BeNull();
        var record = snapshot.Records.Should().ContainSingle().Subject;
        record.Repo.Should().Be("goals-api");
        record.Stage.Should().Be("UAT");
        record.BuildNumber.Should().Be("1.0.77");
        record.Commit.Should().Be("abc123");
        record.Branch.Should().Be("main");
        record.Succeeded.Should().BeTrue();
        snapshot.Warnings.Should().Contain(w => w.Contains("older deployment(s) are not shown", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refused_request_becomes_an_actionable_error_not_an_exception()
    {
        using var source = Source(new Handler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)));

        var snapshot = await source.GetAsync(CancellationToken.None);

        snapshot.Error.Should().Contain("Environments and Build");
        snapshot.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_call_inside_the_cache_window_does_not_hit_Azure_DevOps_again()
    {
        var handler = new Handler(Canned);
        using var source = Source(handler);

        await source.GetAsync(CancellationToken.None);
        var calls = handler.Calls;
        await source.GetAsync(CancellationToken.None);

        handler.Calls.Should().Be(calls);
    }
}

public class AzureDevOpsStageRunsTests
{
    private sealed class Handler(Func<string, string> body) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body(request.RequestUri!.ToString()), Encoding.UTF8, "application/json") });
        }
    }

    private static string Route(string url) =>
        url.Contains("/timeline", StringComparison.Ordinal)
            ? """
                {"records":[
                {"type":"Stage","name":"Deploy to dev","result":"failed","state":"completed","finishTime":"2026-12-16T12:51:16Z"},
                {"type":"Stage","name":"Deploy to uat","result":"skipped","state":"completed"},
                {"type":"Stage","name":"Deploy to alt","state":"inProgress","startTime":"2026-12-16T12:55:00Z"},
                {"type":"Stage","name":"Build","result":"succeeded","state":"completed"},
                {"type":"Job","name":"Deploy to pdn","result":"succeeded","state":"completed"}]}
                """
        : url.Contains("/build/builds?", StringComparison.Ordinal)
            ? """
                {"value":[{"id":10,"buildNumber":"0.0.357","sourceVersion":"abc","sourceBranch":"refs/heads/master","definition":{"name":"mcp"},"_links":{"web":{"href":"https://x/10"}}}]}
                """
        : url.Contains("/build/definitions", StringComparison.Ordinal)
            ? """
                {"value":[{"id":961}]}
                """
            : """
                {"id":"repo-id"}
                """;

    [Fact]
    public async Task Reads_stage_runs_from_build_timelines_and_skips_skipped_and_non_stage_records()
    {
        using var source = new AzureDevOpsPipelineStatusSource(new HttpClient(new Handler(Route)),
            Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { Source = "AzureDevOps", AzureDevOps = new AzureDevOpsOptions { Organization = "o", Project = "p", Stages = ["DEV", "UAT", "ALT", "PDN"] } }),
            NullLogger<AzureDevOpsPipelineStatusSource>.Instance);

        var runs = await source.GetStageRunsAsync("shopfront-mcp", CancellationToken.None);

        runs.Select(r => (r.Stage, r.Result)).Should().BeEquivalentTo([("DEV", "failed"), ("ALT", string.Empty)]);
        runs.Should().OnlyContain(r => r.BuildNumber == "0.0.357" && r.Commit == "abc" && r.Branch == "master");
    }

    [Fact]
    public async Task Looks_back_over_the_last_100_builds()
    {
        var handler = new Handler(Route);
        using var source = new AzureDevOpsPipelineStatusSource(new HttpClient(handler),
            Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { Source = "AzureDevOps", AzureDevOps = new AzureDevOpsOptions { Organization = "o", Project = "p", Stages = ["DEV", "UAT", "ALT", "PDN"] } }),
            NullLogger<AzureDevOpsPipelineStatusSource>.Instance);

        await source.GetStageRunsAsync("shopfront-mcp", CancellationToken.None);

        handler.Urls.Should().Contain(u => u.Contains("/build/builds?definitions=", StringComparison.Ordinal) && u.Contains("$top=100", StringComparison.Ordinal));
    }
}
