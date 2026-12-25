namespace Loom.Mcp.Core.Analysis;

/// <summary>Consumer depends on a package that Publisher builds. Probable when Publisher does not declare the package itself.</summary>
public sealed record PackageLink(string Publisher, string Consumer, string Package, string? Version, bool Probable);
