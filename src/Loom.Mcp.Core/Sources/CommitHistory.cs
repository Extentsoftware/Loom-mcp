using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Sources;

/// <summary>The commits read, newest first. Capped is set when older ones inside the period were left unread.</summary>
public sealed record CommitHistory(IReadOnlyList<CommitFact> Commits, bool Capped = false)
{
    /// <summary>The most commits a source reads for one repo.</summary>
    public const int Limit = 1000;
}
