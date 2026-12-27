namespace Loom.Mcp.Core.Model;

/// <summary>A package a repo builds or depends on. Direction is "publishes", "probably publishes" or "uses"; Ecosystem is one of <see cref="Ecosystems"/>.</summary>
public sealed record PackageFact(string Direction, string Name, string? Version, string SourceFile, string Ecosystem = Ecosystems.NuGet);
