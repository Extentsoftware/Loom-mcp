namespace Loom.Mcp.Core.Analysis;

public sealed record EstateDbUse(string Repo, string ObjectType, string ObjectName, string Operation, string? SourceFile = null);
