namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>Kind is "brief" (an AI summary), "full" or "truncated". FullLength is the size of the whole README in characters.</summary>
public sealed record ReadmeResult(string Kind, int FullLength, string Text, string? Note);
