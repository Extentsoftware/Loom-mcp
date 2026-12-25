namespace Loom.Mcp.Core.Model;

/// <summary>
/// One field of a message type as a repo declares it. Required means not nullable and without a default, so a reader of the
/// type expects a value.
/// </summary>
public sealed record MessageFieldFact(string MessageType, string Field, string FieldType, bool Required, string SourceFile, int Line);
