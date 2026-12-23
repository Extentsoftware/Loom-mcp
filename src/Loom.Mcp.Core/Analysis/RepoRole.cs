namespace Loom.Mcp.Core.Analysis;

/// <summary>A plain-English label for what a repo is, and the evidence for it.</summary>
public sealed record RepoRole(string Label, string Why);
