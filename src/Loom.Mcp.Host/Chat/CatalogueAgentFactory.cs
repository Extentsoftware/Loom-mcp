using Microsoft.Agents.AI;

namespace Loom.Mcp.Host.Chat;

public sealed class CatalogueAgentFactory(IChatClientProvider chatClients, IMcpToolSource tools) : ICatalogueAgentFactory
{
    public async Task<AIAgent> CreateAsync(CancellationToken cancellationToken)
    {
        var catalogueTools = await tools.GetToolsAsync(cancellationToken);
        return new ChatClientAgent(
            chatClients.Create(),
            CatalogueChatPrompt.Instructions,
            "catalogue-assistant",
            "Answers questions about how the repositories connect",
            [.. catalogueTools]);
    }
}
