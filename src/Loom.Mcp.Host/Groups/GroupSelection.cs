namespace Loom.Mcp.Host.Groups;

/// <summary>
/// The group this request or browser session is looking at: the one chosen in the web UI, else the one named by an
/// <c>/mcp/{group}</c> address, else the default.
/// </summary>
public sealed class GroupSelection(CatalogueGroups groups, IHttpContextAccessor http)
{
    private CatalogueGroup? _chosen;

    public CatalogueGroup Current => _chosen ?? FromAddress() ?? groups.Default;

    public void Choose(string? id) => _chosen = groups.Find(id);

    private CatalogueGroup? FromAddress() =>
        http.HttpContext?.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase, out var rest) == true
            ? groups.Find(rest.Value?.Trim('/').Split('/')[0])
            : null;
}
