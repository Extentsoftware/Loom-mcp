namespace Loom.Mcp.Core.Analysis;

public sealed record SystemGroup(string Name, IReadOnlyList<string> Repos, IReadOnlyList<SystemEdge> DependsOn);
