namespace Loom.Mcp.Core.Sources;

/// <summary>Read-only view of one repo's working tree. Paths are relative and use '/'.</summary>
public interface IRepoFiles
{
    IReadOnlyList<string> Paths { get; }

    /// <summary>Returns the file text, or null when it is missing, binary or too large to be useful.</summary>
    string? ReadText(string path);
}
