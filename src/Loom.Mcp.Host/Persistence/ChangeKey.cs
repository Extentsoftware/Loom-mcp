namespace Loom.Mcp.Host.Persistence;

public readonly record struct ChangeKey(string Repo, string Kind, string Detail);
