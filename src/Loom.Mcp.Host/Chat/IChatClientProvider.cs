using Microsoft.Extensions.AI;

namespace Loom.Mcp.Host.Chat;

public interface IChatClientProvider
{
    IChatClient Create();
}
