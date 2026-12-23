using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Chat;

/// <summary>Picks the client for the provider named in <c>Chat:Provider</c>, each time one is asked for, so a change on the Settings page applies at once.</summary>
public sealed class ConfiguredChatClientProvider(
    IOptions<CatalogueChatOptions> options,
    OpenAiChatClientProvider openAi,
    AnthropicChatClientProvider anthropic) : IChatClientProvider
{
    public IChatClient Create() => options.Value.IsAnthropic ? anthropic.Create() : openAi.Create();
}
