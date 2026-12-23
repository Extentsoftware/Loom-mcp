using Loom.Mcp.Core.Scanning;

namespace Loom.Mcp.Host.Persistence;

public interface ICatalogueWriter
{
    /// <summary>Replaces the whole catalogue with this scan, atomically, and records the scan.</summary>
    Task SaveAsync(ScanResult result, DateTimeOffset startedAt, DateTimeOffset finishedAt, CancellationToken cancellationToken);
}
