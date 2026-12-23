using Loom.Mcp.Host.Chat;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Readme;

/// <summary>Writes the brief with the same Azure OpenAI deployment the chat uses. With no chat configured it returns null and the tool falls back to a capped README.</summary>
public sealed class ChatReadmeSummariser(IChatClientProvider chatClients, IOptions<CatalogueChatOptions> options) : IReadmeSummariser
{
    public const int MaxInputChars = 24_000;

    internal const string Instructions = """
        You condense a repository README into a brief for an AI assistant that answers engineers' questions about the repo.
        Write GitHub-flavoured Markdown, at most 180 words, using only these headings and only when the README covers them:
        Purpose (what the service does and for whom, in business terms), Key parts (main components, endpoints or jobs),
        Run and configure (commands, environment variables, config keys that matter), Dependencies (services, data stores,
        queues it needs).
        Keep names, commands, config keys and URLs exactly as written. Leave out badges, licence text, contributor notes and
        marketing. Never add anything the README does not say. Reply with the brief only.
        """;

    private IChatClient? _client;

    public async Task<string?> SummariseAsync(string repo, string readmeText, CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured || string.IsNullOrWhiteSpace(readmeText))
        {
            return null;
        }

        _client ??= chatClients.Create();
        var text = readmeText.Length > MaxInputChars ? readmeText[..MaxInputChars] : readmeText;
        var response = await _client.GetResponseAsync(
            [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, $"Repository: {repo}\n\nREADME:\n{text}")],
            cancellationToken: cancellationToken);
        var brief = response.Text?.Trim();
        return string.IsNullOrEmpty(brief) ? null : brief;
    }
}
