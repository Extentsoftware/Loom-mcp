namespace Loom.Mcp.Host.Persistence.Views;

public sealed record RepoNameList(int Total, string Note, IReadOnlyList<string> Names);
