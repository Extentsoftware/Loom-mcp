namespace Loom.Mcp.Core.Sources;

/// <summary>A repo a source can open. Open is deferred so a source can list cheaply.</summary>
public sealed record RepoHandle(string Name, string? Url, string? Branch, Func<CancellationToken, Task<IRepoFiles>> Open)
{
    /// <summary>The configured source that listed the repo. Null when there is only the source itself to go on.</summary>
    public string? SourceId { get; init; }

    /// <summary>The files come from a clone on this machine, so <see cref="Branch"/> is whatever it has checked out.</summary>
    public bool OnDisk { get; init; }

    /// <summary>Commits on the default branch since a date. Null when the source has no history to give.</summary>
    public Func<DateTimeOffset, CancellationToken, Task<CommitHistory>>? History { get; init; }
}
