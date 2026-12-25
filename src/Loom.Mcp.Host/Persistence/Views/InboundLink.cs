namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>Another repo whose configuration points at this one.</summary>
public sealed record InboundLink(string Repo, string ConfigKey, string Url, string? SourceFile = null, int Line = 0, string? ResolvedBy = null);
