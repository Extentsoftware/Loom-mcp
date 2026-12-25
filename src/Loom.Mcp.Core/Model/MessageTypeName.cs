namespace Loom.Mcp.Core.Model;

/// <summary>A message type is stored with its namespace when the code proves it, and bare when it does not.</summary>
public static class MessageTypeName
{
    public static string WithoutNamespace(string name) => name[(name.LastIndexOf('.') + 1)..];
}
