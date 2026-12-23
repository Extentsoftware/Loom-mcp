namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>A database object a repo touches with one operation, collapsed across files. Units names the deployments built from the files that touch it (empty when the repo has none).</summary>
public sealed record DbObjectUse(string ObjectType, string ObjectName, string Operation, int FileCount, string ExampleFile, IReadOnlyList<string> Units);
