namespace Loom.Mcp.Host.Readme;

/// <summary>Briefs live outside the Repos table, which a scan replaces, so one survives until its README changes.</summary>
public interface IReadmeBriefStore
{
    /// <summary>The stored brief for the repo, only when it was made from a README with this hash.</summary>
    Task<string?> GetAsync(string repo, string textHash, CancellationToken cancellationToken);

    Task SaveAsync(string repo, string textHash, string brief, CancellationToken cancellationToken);
}
