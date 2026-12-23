using Loom.Mcp.Host.Chat;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Tests.Chat;

public class CatalogueChatSessionTests
{
    [Fact]
    public async Task Not_configured_session_refuses_to_ask()
    {
        var session = new CatalogueChatSession(new CatalogueAgentFactory(new FixedProvider(new ScriptedClient()), new FakeTools()), Options.Create(new CatalogueChatOptions()));

        var act = async () => { await foreach (var _ in session.AskAsync("hi", CancellationToken.None)) { } };

        await act.Should().ThrowAsync<ChatNotConfiguredException>();
    }

    [Fact]
    public async Task A_tool_call_round_trip_streams_the_tool_name_then_the_answer()
    {
        var tools = new FakeTools();
        var session = Session(new ScriptedClient(), tools);

        var chunks = new List<ChatChunk>();
        await foreach (var chunk in session.AskAsync("who calls billing?", CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        chunks.Should().Contain(c => c.ToolName == "catalogue_get_dependencies" && c.ToolCallId == "call1" && c.ToolArguments == "repo=billing-api");
        chunks.Should().Contain(c => c.ToolFinished && c.ToolCallId == "call1");
        chunks.Select(c => c.Usage).OfType<TokenUsage>().Should().ContainSingle().Which.Total.Should().Be(150);
        string.Concat(chunks.Where(c => c.Text is not null).Select(c => c.Text)).Should().Contain("web-bff");
        tools.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Follow_up_questions_keep_the_conversation()
    {
        var client = new ScriptedClient();
        var session = Session(client, new FakeTools());

        await Drain(session, "first");
        await Drain(session, "second");

        client.LastMessageCount.Should().BeGreaterThan(3);
    }

    [Fact]
    public async Task Reset_starts_a_fresh_conversation()
    {
        var client = new ScriptedClient();
        var session = Session(client, new FakeTools());

        await Drain(session, "first");
        session.Reset();
        await Drain(session, "again");

        client.LastMessageCount.Should().BeLessThan(4);
    }

    private static CatalogueChatSession Session(IChatClient client, IMcpToolSource tools) =>
        new(new CatalogueAgentFactory(new FixedProvider(client), tools),
            Options.Create(new CatalogueChatOptions { Endpoint = "https://example.invalid", Deployment = "d" }));

    private static async Task Drain(CatalogueChatSession session, string question)
    {
        await foreach (var _ in session.AskAsync(question, CancellationToken.None))
        {
        }
    }

    private sealed class FixedProvider(IChatClient client) : IChatClientProvider
    {
        public IChatClient Create() => client;
    }

    private sealed class FakeTools : IMcpToolSource
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<AITool>> GetToolsAsync(CancellationToken cancellationToken)
        {
            var tool = AIFunctionFactory.Create(
                (string repo) =>
                {
                    Calls++;
                    return $"{repo} is called by web-bff";
                },
                "catalogue_get_dependencies",
                "Dependencies of a repo");
            return Task.FromResult<IReadOnlyList<AITool>>([tool]);
        }
    }

    /// <summary>Asks for the tool on the first turn of each question, then answers from the tool result.</summary>
    private sealed class ScriptedClient : IChatClient
    {
        public int LastMessageCount { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var list = messages.ToList();
            LastMessageCount = list.Count;
            await Task.Yield();

            var last = list[^1];
            var toolResult = last.Contents.OfType<FunctionResultContent>().FirstOrDefault();
            if (toolResult is null)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant,
                    [new FunctionCallContent("call1", "catalogue_get_dependencies", new Dictionary<string, object?> { ["repo"] = "billing-api" })]);
            }
            else
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, $"Result: {toolResult.Result}");
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(new UsageDetails { InputTokenCount = 120, OutputTokenCount = 30, TotalTokenCount = 150 })]);
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
