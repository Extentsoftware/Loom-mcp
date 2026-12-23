namespace Loom.Mcp.Host.Persistence.Records;

internal sealed record RepoSummaryRow(
    string Name,
    string? Url,
    string? Branch,
    string? ReadmeSummary,
    string? HostingKinds,
    long Endpoints,
    long DatabaseObjects,
    long BusLinks)
{
    public const string Columns = """
        r.Name, r.Url, r.Branch, r.ReadmeSummary,
        COALESCE((SELECT group_concat(DISTINCT h.Kind) FROM Hosting h WHERE h.Repo = r.Name), '') AS HostingKinds,
        (SELECT COUNT(*) FROM Endpoints e WHERE e.Repo = r.Name) AS Endpoints,
        (SELECT COUNT(*) FROM DbAccess d WHERE d.Repo = r.Name) AS DatabaseObjects,
        (SELECT COUNT(*) FROM BusLinks b WHERE b.Repo = r.Name) AS BusLinks
        """;
}
