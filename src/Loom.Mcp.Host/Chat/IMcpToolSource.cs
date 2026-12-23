using Microsoft.Extensions.AI;

namespace Loom.Mcp.Host.Chat;

public interface IMcpToolSource
{
    Task<IReadOnlyList<AITool>> GetToolsAsync(CancellationToken cancellationToken);
}
