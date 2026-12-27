namespace Loom.Mcp.Host.Overview;

public interface IRepoPurposeWriter
{
    /// <summary>False when no model is configured, so there is no point gathering facts.</summary>
    bool IsAvailable { get; }

    /// <summary>A short statement of what the repo is for, worked out from its scanned facts; null when no model is configured.</summary>
    Task<string?> WriteAsync(string repo, string facts, CancellationToken cancellationToken);
}
