namespace Loom.Mcp.Core.Analysis;

/// <summary>Who is affected if something changes. Direct items are proven by the catalogue; Indirect ones are one step further out.</summary>
public sealed record ImpactResult(string Kind, string Name, IReadOnlyList<string> Matched, IReadOnlyList<ImpactItem> Direct, IReadOnlyList<ImpactItem> Indirect, IReadOnlyList<string> Notes);
