namespace Loom.Mcp.Core.Analysis;

/// <summary>The versions of one package a repo declares, and how far the oldest of them is behind.</summary>
public sealed record PackageRepoUse(string Repo, IReadOnlyList<string> Versions, VersionLag Lag);
