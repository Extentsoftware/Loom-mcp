namespace Loom.Mcp.Core.Analysis;

/// <summary>One file of a unified diff. Path is the old path when there is one, because the catalogue knows the old code.</summary>
public sealed record DiffFile(string Path, IReadOnlyList<string> Removed, IReadOnlyList<string> Added);
