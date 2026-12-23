namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>One other repo that touches database objects the subject repo also touches.</summary>
public sealed record SharedRepoBrief(string Repo, int Objects, IReadOnlyList<string> Examples);
