namespace Loom.Mcp.Core.Scanning;

/// <summary>Where a scan is up to. Total is 0 until the source has listed its repos.</summary>
public sealed record ScanProgress(string Phase, int Total, int Done, int Failed);
