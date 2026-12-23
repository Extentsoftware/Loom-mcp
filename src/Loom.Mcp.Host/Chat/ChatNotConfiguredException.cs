namespace Loom.Mcp.Host.Chat;

public sealed class ChatNotConfiguredException()
    : InvalidOperationException("Chat is not configured. Set Chat:Endpoint and Chat:Deployment (and optionally Chat:ApiKey).");
