namespace Loom.Mcp.Host.Persistence.Views;

public sealed record RepoSummary(
    string Name,
    string? Url,
    string? Branch,
    string? ReadmeSummary,
    IReadOnlyList<string> Hosting,
    int Endpoints,
    int DatabaseObjects,
    int BusLinks)
{
    /// <summary>The configured source the repo came from.</summary>
    public string? Source { get; init; }
}
