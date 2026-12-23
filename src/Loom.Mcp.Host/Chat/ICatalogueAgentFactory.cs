using Microsoft.Agents.AI;

namespace Loom.Mcp.Host.Chat;

public interface ICatalogueAgentFactory
{
    Task<AIAgent> CreateAsync(CancellationToken cancellationToken);
}
