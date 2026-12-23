namespace Loom.Mcp.Host.Security;

internal static partial class AuthLog
{
    [LoggerMessage(Level = LogLevel.Error, Message = "B2C sign-in failed: {Reason}")]
    public static partial void RemoteFailure(ILogger logger, Exception? exception, string reason);
}
