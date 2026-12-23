namespace Loom.Mcp.Host.Chat;

public sealed class CatalogueChatOptions
{
    public const string SectionName = "Chat";

    public const string AzureOpenAi = "AzureOpenAI";
    public const string OpenAi = "OpenAI";
    public const string OpenAiCompatible = "OpenAICompatible";
    public const string Anthropic = "Anthropic";

    /// <summary>"AzureOpenAI" (default), "OpenAI", "OpenAICompatible" (any server that speaks the OpenAI API: Ollama, vLLM, LM Studio, OpenRouter, a gateway) or "Anthropic".</summary>
    public string Provider { get; set; } = AzureOpenAi;

    /// <summary>
    /// Azure OpenAI: the resource endpoint, for example https://my-resource.openai.azure.com/. OpenAICompatible: the base URL, for example http://localhost:11434/v1.
    /// OpenAI and Anthropic: only to use a gateway in front of the service.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>The model: the Azure OpenAI deployment name, or the model name for the other providers.</summary>
    public string? Deployment { get; set; }

    /// <summary>
    /// The key. Required for OpenAI and Anthropic, optional for OpenAICompatible (local servers often have none). Without one, Azure OpenAI signs in with DefaultAzureCredential.
    /// Supply it through user-secrets, an environment variable or the Settings page, never a file in the repo.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Which OpenAI API to call: "Responses" or "ChatCompletions". Blank picks Responses for Azure OpenAI and OpenAI (reasoning models reject tools on chat completions)
    /// and ChatCompletions for OpenAICompatible, because most servers only offer that one.
    /// </summary>
    public string? Api { get; set; }

    /// <summary>The most tokens Claude may write in one reply. Anthropic only.</summary>
    public int MaxOutputTokens { get; set; } = 8192;

    /// <summary>The MCP server the agent calls. It defaults to this host's own endpoint, and can point at any catalogue MCP.</summary>
    public string McpUrl { get; set; } = "http://localhost:5180/mcp";

    public bool IsOpenAi => Is(OpenAi);

    public bool IsOpenAiCompatible => Is(OpenAiCompatible);

    public bool IsAnthropic => Is(Anthropic);

    public bool UsesChatCompletions => string.IsNullOrWhiteSpace(Api)
        ? IsOpenAiCompatible
        : string.Equals(Api.Trim(), "ChatCompletions", StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Deployment)
        && (IsOpenAi || IsAnthropic ? !string.IsNullOrWhiteSpace(ApiKey) : !string.IsNullOrWhiteSpace(Endpoint));

    private bool Is(string provider) => string.Equals(Provider, provider, StringComparison.OrdinalIgnoreCase);
}
