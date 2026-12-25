namespace Loom.Mcp.Core.Model;

/// <summary>A NuGet package a repo builds or depends on. Direction is "publishes", "probably publishes" or "uses".</summary>
public sealed record PackageFact(string Direction, string Name, string? Version, string SourceFile);
