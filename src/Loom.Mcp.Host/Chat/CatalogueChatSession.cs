using System.Runtime.CompilerServices;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Chat;

/// <summary>One conversation (one browser circuit). It keeps the agent session so follow-up questions have context.</summary>
public sealed class CatalogueChatSession(ICatalogueAgentFactory agents, IOptions<CatalogueChatOptions> options)
{
    private AIAgent? _agent;
    private AgentSession? _session;

    public bool IsConfigured => options.Value.IsConfigured;

    public async IAsyncEnumerable<ChatChunk> AskAsync(string question, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new ChatNotConfiguredException();
        }

        _agent ??= await agents.CreateAsync(cancellationToken);
        _session ??= await _agent.CreateSessionAsync(cancellationToken);

        await foreach (var update in _agent.RunStreamingAsync(question, _session, cancellationToken: cancellationToken))
        {
            foreach (var content in update.Contents)
            {
                var chunk = ToChunk(content);
                if (chunk is not null)
                {
                    yield return chunk;
                }
            }
        }
    }

    private static ChatChunk? ToChunk(AIContent content) => content switch
    {
        FunctionCallContent call => new ChatChunk(null, call.Name) { ToolCallId = call.CallId, ToolArguments = Describe(call.Arguments), ToolArgumentValues = Values(call.Arguments) },
        FunctionResultContent result => new ChatChunk(null, null) { ToolCallId = result.CallId, ToolFinished = true, ToolFailed = result.Exception is not null, ToolResultJson = ResultText(result.Result) },
        UsageContent usage => new ChatChunk(null, null) { Usage = new TokenUsage(usage.Details.InputTokenCount ?? 0, usage.Details.OutputTokenCount ?? 0, usage.Details.TotalTokenCount ?? 0, usage.Details.CachedInputTokenCount ?? 0) },
        TextContent { Text.Length: > 0 } text => new ChatChunk(text.Text, null),
        _ => null,
    };

    private static Dictionary<string, string?>? Values(IDictionary<string, object?>? arguments) =>
        arguments?.ToDictionary(a => a.Key, a => a.Value?.ToString(), StringComparer.OrdinalIgnoreCase);

    private static string? ResultText(object? result) => result switch
    {
        null => null,
        string text => text,
        System.Text.Json.JsonElement element => element.GetRawText(),
        _ => System.Text.Json.JsonSerializer.Serialize(result),
    };

    private static string? Describe(IDictionary<string, object?>? arguments)
    {
        if (arguments is null || arguments.Count == 0)
        {
            return null;
        }

        var text = string.Join(", ", arguments.Select(a => $"{a.Key}={a.Value}"));
        return text.Length <= 80 ? text : text[..80] + "…";
    }

    public void Reset() => _session = null;
}
