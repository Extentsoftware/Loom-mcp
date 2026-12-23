namespace Loom.Mcp.Host.Readme;

public interface IReadmeSummariser
{
    /// <summary>A compact brief of the README for an agent, or null when no summariser is configured or it produced nothing.</summary>
    Task<string?> SummariseAsync(string repo, string readmeText, CancellationToken cancellationToken);
}
