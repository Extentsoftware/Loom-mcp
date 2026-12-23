namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>One difference between two scans. ChangeType is "added" or "removed".</summary>
public sealed record ChangeEntry(string At, string Repo, string Kind, string ChangeType, string Detail);
