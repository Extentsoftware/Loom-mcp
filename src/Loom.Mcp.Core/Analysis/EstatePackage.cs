namespace Loom.Mcp.Core.Analysis;

/// <summary>One repo's relation to a NuGet package. Direction is "publishes", "probably publishes" or "uses".</summary>
public sealed record EstatePackage(string Repo, string Direction, string Name, string? Version);
