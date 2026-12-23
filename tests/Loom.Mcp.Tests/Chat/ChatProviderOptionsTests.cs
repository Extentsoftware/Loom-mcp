using Loom.Mcp.Host.Chat;
using FluentAssertions;

namespace Loom.Mcp.Tests.Chat;

public class ChatProviderOptionsTests
{
    [Fact]
    public void Azure_openai_needs_an_endpoint_and_a_deployment() =>
        new CatalogueChatOptions { Endpoint = "https://x", Deployment = "d" }.IsConfigured.Should().BeTrue();

    [Fact]
    public void Openai_needs_a_key_and_a_model_but_no_endpoint()
    {
        new CatalogueChatOptions { Provider = "OpenAI", Deployment = "gpt-x" }.IsConfigured.Should().BeFalse();
        new CatalogueChatOptions { Provider = "openai", Deployment = "gpt-x", ApiKey = "sk-1" }.IsConfigured.Should().BeTrue();
    }

    [Fact]
    public void The_chat_client_is_built_for_either_provider()
    {
        var azure = new OpenAiChatClientProvider(Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { Endpoint = "https://x.openai.azure.com", Deployment = "d", ApiKey = "k" }));
        var openAi = new OpenAiChatClientProvider(Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { Provider = "OpenAI", Deployment = "gpt-x", ApiKey = "sk-1" }));

        azure.Create().Should().NotBeNull();
        openAi.Create().Should().NotBeNull();
    }

    [Fact]
    public void An_openai_compatible_server_needs_an_endpoint_and_a_model_but_no_key()
    {
        new CatalogueChatOptions { Provider = "OpenAICompatible", Deployment = "llama3.1" }.IsConfigured.Should().BeFalse();
        new CatalogueChatOptions { Provider = "openaicompatible", Endpoint = "http://localhost:11434/v1", Deployment = "llama3.1" }.IsConfigured.Should().BeTrue();
    }

    [Fact]
    public void Anthropic_needs_a_key_and_a_model_but_no_endpoint()
    {
        new CatalogueChatOptions { Provider = "Anthropic", Deployment = "claude-sonnet-4-5" }.IsConfigured.Should().BeFalse();
        new CatalogueChatOptions { Provider = "anthropic", Deployment = "claude-sonnet-4-5", ApiKey = "sk-ant-1" }.IsConfigured.Should().BeTrue();
    }

    [Theory]
    [InlineData("AzureOpenAI", null, false)]
    [InlineData("OpenAI", null, false)]
    [InlineData("OpenAICompatible", null, true)]
    [InlineData("OpenAICompatible", "Responses", false)]
    [InlineData("OpenAI", "ChatCompletions", true)]
    [InlineData("OpenAI", "chatcompletions", true)]
    public void The_openai_api_defaults_to_what_the_provider_supports(string provider, string? api, bool chatCompletions) =>
        new CatalogueChatOptions { Provider = provider, Api = api }.UsesChatCompletions.Should().Be(chatCompletions);

    [Fact]
    public void The_configured_provider_decides_which_client_is_built()
    {
        IChatClientProvider Make(CatalogueChatOptions o)
        {
            var options = Microsoft.Extensions.Options.Options.Create(o);
            return new ConfiguredChatClientProvider(options, new OpenAiChatClientProvider(options), new AnthropicChatClientProvider(options));
        }

        Make(new CatalogueChatOptions { Provider = "Anthropic", Deployment = "claude-x", ApiKey = "k" }).Create().GetType().Name.Should().Contain("Anthropic");
        Make(new CatalogueChatOptions { Provider = "OpenAICompatible", Endpoint = "http://localhost:1/v1", Deployment = "m" }).Create().Should().NotBeNull();
        Make(new CatalogueChatOptions { Provider = "Anthropic" }).Invoking(p => p.Create()).Should().Throw<ChatNotConfiguredException>();
    }
}
