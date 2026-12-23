namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>One repo's use of one database object with one operation, collapsed across files.</summary>
public sealed record DbUsageHit(string Repo, string ObjectType, string ObjectName, string Operation, int FileCount, string ExampleFile);
