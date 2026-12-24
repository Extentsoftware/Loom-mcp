namespace Loom.Mcp.Core.Scanning;

public sealed record ScanFailure(string Repo, string Message, string? Source = null);
