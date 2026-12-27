using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

public sealed record PackageLink(string Publisher, string Consumer, string Package, string? Version, bool Probable, string Ecosystem = Ecosystems.NuGet);
