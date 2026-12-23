using System.Collections.Concurrent;
using FluentAssertions;
using Loom.Mcp.Host.Chat;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Loom.Mcp.Tests.Chat;

/// <summary>Points each provider at a stand-in server on this machine and checks the request it sends: the path, the key and the model.</summary>
public sealed class ChatProviderWireTests : IAsyncLifetime
{
    private readonly ConcurrentQueue<(string Path, string Auth, string Body)> _requests = new();
    private WebApplication _app = null!;
    private string _baseUrl = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.MapPost("/v1/chat/completions", async (HttpContext http) =>
        {
            await Record(http);
            return Results.Text(
                """{"id":"c1","object":"chat.completion","created":1,"model":"llama3.1","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"hello from compat"}}],"usage":{"prompt_tokens":3,"completion_tokens":4,"total_tokens":7}}""",
                "application/json");
        });
        _app.MapPost("/v1/messages", async (HttpContext http) =>
        {
            await Record(http);
            return Results.Text(
                """{"id":"m1","type":"message","role":"assistant","model":"claude-x","content":[{"type":"text","text":"hello from claude"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":3,"output_tokens":4}}""",
                "application/json");
        });
        await _app.StartAsync(TestContext.Current.CancellationToken);
        _baseUrl = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private async Task Record(HttpContext http)
    {
        using var reader = new StreamReader(http.Request.Body);
        var auth = http.Request.Headers.Authorization.ToString() + http.Request.Headers["x-api-key"].ToString();
        _requests.Enqueue((http.Request.Path, auth, await reader.ReadToEndAsync()));
    }

    [Fact]
    public async Task An_openai_compatible_server_gets_chat_completions_for_the_named_model_without_a_key()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { Provider = "OpenAICompatible", Endpoint = _baseUrl + "/v1", Deployment = "llama3.1" });

        var reply = await new OpenAiChatClientProvider(options).Create().GetResponseAsync("hi", cancellationToken: TestContext.Current.CancellationToken);

        reply.Text.Should().Be("hello from compat");
        var request = _requests.Single();
        request.Path.Should().Be("/v1/chat/completions");
        request.Body.Should().Contain("\"model\":\"llama3.1\"");
        request.Auth.Should().Contain("not-needed");
    }

    [Fact]
    public async Task An_openai_compatible_server_gets_the_key_when_one_is_set()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { Provider = "OpenAICompatible", Endpoint = _baseUrl + "/v1", Deployment = "m", ApiKey = "sk-real" });

        await new OpenAiChatClientProvider(options).Create().GetResponseAsync("hi", cancellationToken: TestContext.Current.CancellationToken);

        _requests.Single().Auth.Should().Contain("sk-real");
    }

    [Fact]
    public async Task Anthropic_gets_the_messages_api_with_the_key_the_model_and_the_reply_limit()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { Provider = "Anthropic", Endpoint = _baseUrl, Deployment = "claude-x", ApiKey = "sk-ant-real", MaxOutputTokens = 1234 });

        var reply = await new AnthropicChatClientProvider(options).Create().GetResponseAsync("hi", cancellationToken: TestContext.Current.CancellationToken);

        reply.Text.Should().Be("hello from claude");
        var request = _requests.Single();
        request.Path.Should().Be("/v1/messages");
        request.Auth.Should().Contain("sk-ant-real");
        request.Body.Should().Contain("\"model\":\"claude-x\"").And.Contain("1234");
    }
}
