using System.ClientModel;
using System.ClientModel.Primitives;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace Loom.Mcp.Host.Chat;

/// <summary>
/// Builds the chat client for Azure OpenAI (an API key when one is configured, otherwise DefaultAzureCredential), OpenAI, or any server that speaks the OpenAI API.
/// Azure OpenAI and OpenAI use the Responses API because reasoning deployments reject tools on chat completions. A compatible server uses chat completions unless told otherwise.
/// </summary>
// The SDK still marks the Responses API and token-policy constructor experimental.
#pragma warning disable OPENAI001
public sealed class OpenAiChatClientProvider(IOptions<CatalogueChatOptions> options) : IChatClientProvider
{
    private const string Scope = "https://cognitiveservices.azure.com/.default";

    /// <summary>The OpenAI client insists on a key. A local server that ignores the Authorization header accepts any text.</summary>
    private const string KeyForServersWithoutOne = "not-needed";

    public IChatClient Create()
    {
        var settings = options.Value;
        if (!settings.IsConfigured)
        {
            throw new ChatNotConfiguredException();
        }

        var client = CreateClient(settings);
        return settings.UsesChatCompletions
            ? client.GetChatClient(settings.Deployment).AsIChatClient()
            : client.GetResponsesClient().AsIChatClient(settings.Deployment);
    }

    private static OpenAIClient CreateClient(CatalogueChatOptions settings)
    {
        if (settings.IsOpenAi || settings.IsOpenAiCompatible)
        {
            var openAiOptions = new OpenAIClientOptions();
            if (!string.IsNullOrWhiteSpace(settings.Endpoint))
            {
                openAiOptions.Endpoint = new Uri(settings.Endpoint);
            }

            return new OpenAIClient(new ApiKeyCredential(string.IsNullOrWhiteSpace(settings.ApiKey) ? KeyForServersWithoutOne : settings.ApiKey), openAiOptions);
        }

        var clientOptions = new OpenAIClientOptions { Endpoint = new Uri(settings.Endpoint!.TrimEnd('/') + "/openai/v1/") };
        return string.IsNullOrWhiteSpace(settings.ApiKey)
            ? new OpenAIClient(new BearerTokenPolicy(new DefaultAzureCredential(), Scope), clientOptions)
            : new OpenAIClient(new ApiKeyCredential(settings.ApiKey), clientOptions);
    }
}
#pragma warning restore OPENAI001
