namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>A database object this repo touches that another repo also touches.</summary>
public sealed record SharedDbObject(string ObjectType, string ObjectName, string Repo, string Operation);
