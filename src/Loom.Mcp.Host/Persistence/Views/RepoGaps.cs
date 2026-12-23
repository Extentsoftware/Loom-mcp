namespace Loom.Mcp.Host.Persistence.Views;

public sealed record RepoGaps(string Repo, IReadOnlyList<string> Gaps);
