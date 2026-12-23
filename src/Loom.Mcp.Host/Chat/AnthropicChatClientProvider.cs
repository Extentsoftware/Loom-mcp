using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Chat;

/// <summary>Builds the chat client for Claude through the Anthropic API, or a gateway that forwards to it when an endpoint is set.</summary>
public sealed class AnthropicChatClientProvider(IOptions<CatalogueChatOptions> options) : IChatClientProvider
{
    public IChatClient Create()
    {
        var settings = options.Value;
        if (!settings.IsConfigured)
        {
            throw new ChatNotConfiguredException();
        }

        IAnthropicClient client = new AnthropicClient { ApiKey = settings.ApiKey! };
        if (!string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            client = client.WithOptions(o => o with { BaseUrl = settings.Endpoint });
        }

        return client.AsIChatClient(settings.Deployment!, settings.MaxOutputTokens);
    }
}
