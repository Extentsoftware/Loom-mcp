using System.IO.Compression;
using System.Net;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Tests.Sources;

public class AzureDevOpsRepoSourceTests
{
    private sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    private static AzureDevOpsRepoSource Source(ScriptedHandler handler) =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new CatalogueOptions
        {
            AzureDevOps = new AzureDevOpsOptions { Token = "t", MaxAttempts = 3, RetryDelayMilliseconds = 0 },
        }));

    private const string RepoList = """{"value":[{"id":"1","name":"goals-api","defaultBranch":"refs/heads/master","webUrl":"https://x/goals-api"},{"id":"2","name":"off","isDisabled":true}]}""";

    private static byte[] Zip()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("README.md").Open());
            writer.Write("# Goals");
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task Lists_enabled_repos_and_downloads_one_as_files()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsolutePath.EndsWith("repositories", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(RepoList) }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip()) });

        var handles = await Source(handler).ListAsync(TestContext.Current.CancellationToken);
        var files = await handles.Single().Open(TestContext.Current.CancellationToken);

        handles.Single().Should().BeEquivalentTo(new { Name = "goals-api", Branch = "master", Url = "https://x/goals-api" }, o => o.ExcludingMissingMembers());
        files.ReadText("README.md").Should().Be("# Goals");
    }

    [Fact]
    public async Task Retries_a_network_failure_but_not_an_http_error_status()
    {
        var failures = 2;
        var flaky = new ScriptedHandler(_ => failures-- > 0
            ? throw new HttpRequestException("No such host is known.")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(RepoList) });
        var notFound = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        (await Source(flaky).ListAsync(TestContext.Current.CancellationToken)).Should().ContainSingle();
        flaky.Calls.Should().Be(3);

        var act = () => Source(notFound).ListAsync(TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<HttpRequestException>();
        notFound.Calls.Should().Be(1);
    }
}
