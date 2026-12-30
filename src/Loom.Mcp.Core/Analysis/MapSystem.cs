namespace Loom.Mcp.Core.Analysis;

/// <summary>A system on the map. Shown ones are drawn on the whole map; the rest only when one of their people is chosen.</summary>
public sealed record MapSystem(string Name, int Repos, int Links, bool Shown, double X, double Y, double Z);
