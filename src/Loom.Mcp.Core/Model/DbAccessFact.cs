namespace Loom.Mcp.Core.Model;

/// <summary>
/// A database touch. ObjectType is "database", "table" or "procedure".
/// Operation is "connects", "read", "write", "exec" or "owns" (a db-* repo that creates the object).
/// </summary>
public sealed record DbAccessFact(string ObjectType, string ObjectName, string Operation, string SourceFile);
