namespace Loom.Mcp.Core.Analysis;

/// <summary>Something a change touches that others may depend on. Risk is "breaking" when something was taken away, else "review".</summary>
public sealed record ChangeFinding(string Risk, string What, string File, IReadOnlyList<ImpactItem> Affected);
