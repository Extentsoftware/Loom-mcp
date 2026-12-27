using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>One repo's relation to a package. Direction is "publishes", "probably publishes" or "uses".</summary>
public sealed record EstatePackage(string Repo, string Direction, string Name, string? Version, string Ecosystem = Ecosystems.NuGet);
