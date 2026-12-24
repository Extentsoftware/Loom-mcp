namespace Loom.Mcp.Core.Sources;

/// <summary>A repo a source can open. Open is deferred so a source can list cheaply.</summary>
public sealed record RepoHandle(string Name, string? Url, string? Branch, Func<CancellationToken, Task<IRepoFiles>> Open)
{
    /// <summary>The configured source that listed the repo. Null when there is only the source itself to go on.</summary>
    public string? SourceId { get; init; }
}
