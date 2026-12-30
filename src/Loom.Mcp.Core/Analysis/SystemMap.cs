namespace Loom.Mcp.Core.Analysis;

/// <summary>The systems, how strongly they are linked and who is working on them.</summary>
public sealed record SystemMap(IReadOnlyList<MapSystem> Systems, IReadOnlyList<MapLink> Links, IReadOnlyList<MapPerson> People);
