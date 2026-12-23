using System.Net;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Tests.Sources;

public class AzureDevOpsAuthTests
{
    private sealed class FakeTokens(string token) : IAzureDevOpsTokenProvider
    {
        public int Calls { get; private set; }

        public Task<string> GetTokenAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(token);
        }
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    [Fact]
    public async Task A_pat_uses_basic_auth_and_never_asks_for_a_token()
    {
        var tokens = new FakeTokens("from-credential");

        var header = await AzureDevOpsAuth.ResolveAsync(new AzureDevOpsOptions { Pat = "p", Token = "t" }, tokens, TestContext.Current.CancellationToken);

        header.Scheme.Should().Be("Basic");
        header.Parameter.Should().Be("OnA=");
        tokens.Calls.Should().Be(0);
    }

    [Fact]
    public async Task A_configured_token_is_used_before_the_credential()
    {
        var tokens = new FakeTokens("from-credential");

        var header = await AzureDevOpsAuth.ResolveAsync(new AzureDevOpsOptions { Token = "t" }, tokens, TestContext.Current.CancellationToken);

        header.Should().BeEquivalentTo(new { Scheme = "Bearer", Parameter = "t" });
        tokens.Calls.Should().Be(0);
    }

    [Fact]
    public async Task With_nothing_configured_it_falls_back_to_the_default_credential()
    {
        var tokens = new FakeTokens("from-credential");

        var header = await AzureDevOpsAuth.ResolveAsync(new AzureDevOpsOptions(), tokens, TestContext.Current.CancellationToken);

        header.Should().BeEquivalentTo(new { Scheme = "Bearer", Parameter = "from-credential" });
    }

    [Fact]
    public async Task The_handler_asks_for_a_token_on_every_request_so_a_long_scan_survives_expiry()
    {
        var tokens = new FakeTokens("fresh");
        var inner = new CapturingHandler();
        var handler = new AzureDevOpsAuthHandler(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions()), tokens) { InnerHandler = inner };
        using var invoker = new HttpMessageInvoker(handler);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://dev.azure.com/x"), TestContext.Current.CancellationToken);
        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://dev.azure.com/x"), TestContext.Current.CancellationToken);

        tokens.Calls.Should().Be(2);
        inner.Seen!.Headers.Authorization!.Parameter.Should().Be("fresh");
    }
}
