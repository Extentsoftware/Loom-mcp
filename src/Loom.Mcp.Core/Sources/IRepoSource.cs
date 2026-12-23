namespace Loom.Mcp.Core.Sources;

public interface IRepoSource
{
    Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken);
}
