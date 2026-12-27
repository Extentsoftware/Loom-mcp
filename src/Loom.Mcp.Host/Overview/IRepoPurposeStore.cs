namespace Loom.Mcp.Host.Overview;

public interface IRepoPurposeStore
{
    /// <summary>The stored purpose and the hash of the facts it was written from, or null.</summary>
    Task<(string FactsHash, string Purpose)?> GetAsync(string repo, CancellationToken cancellationToken);

    Task SaveAsync(string repo, string factsHash, string purpose, CancellationToken cancellationToken);
}
