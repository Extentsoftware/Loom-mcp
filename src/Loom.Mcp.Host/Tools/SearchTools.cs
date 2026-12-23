using System.ComponentModel;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class SearchTools
{
    [McpServerTool(Name = "catalogue_search", ReadOnly = true)]
    [Description("Free-text search across repo names and READMEs, endpoint routes, database objects and Service Bus topics, message types and subscriptions. Use when you do not know which area a term belongs to.")]
    public static Task<IReadOnlyList<SearchHit>> SearchAsync(
        ICatalogueReader catalogue,
        [Description("Text to look for.")] string text,
        [Description("Maximum rows, 1 to 200. Default 50.")] int limit = 50,
        CancellationToken cancellationToken = default) =>
        catalogue.SearchAsync(text, Math.Clamp(limit, 1, 200), cancellationToken);

    [McpServerTool(Name = "catalogue_get_scan_status", ReadOnly = true)]
    [Description("When the catalogue was last scanned, how many repos it holds, and which repos failed to scan. Check this if results look stale or a repo is missing.")]
    public static Task<ScanStatus> GetScanStatusAsync(ICatalogueReader catalogue, CancellationToken cancellationToken = default) =>
        catalogue.GetScanStatusAsync(cancellationToken);
}
