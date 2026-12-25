namespace Loom.Mcp.Core.Analysis;

public sealed record BusMapRow(string Repo, string Direction, string? Topic, string? Subscription, string? MessageType, string? SourceFile = null);
