namespace Loom.Mcp.Host.Components;

public partial class PipelineStatus
{
    // Here rather than in the .razor file: the logging source generator does not see Razor code.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Pipeline status for {Repo} could not be read")]
    private static partial void LogFailed(ILogger logger, Exception exception, string repo);
}
