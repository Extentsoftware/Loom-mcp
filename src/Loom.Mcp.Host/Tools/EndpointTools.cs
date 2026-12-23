using System.ComponentModel;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class EndpointTools
{
    [McpServerTool(Name = "catalogue_find_endpoints", ReadOnly = true)]
    [Description("HTTP endpoints across repos. 'external' is public or gateway-facing; 'internal' is pod-to-pod (guessed from 'internal' in the route, file or controller name).")]
    public static Task<IReadOnlyList<EndpointHit>> FindEndpointsAsync(
        ICatalogueReader catalogue,
        [Description("Optional text matched against the route, for example 'goals' or '/api/suppliers'.")] string? text = null,
        [Description("Optional: 'external' or 'internal'.")] string? visibility = null,
        [Description("Optional exact repo name to restrict to.")] string? repo = null,
        [Description("Maximum rows, 1 to 500. Default 100.")] int limit = 100,
        CancellationToken cancellationToken = default) =>
        catalogue.FindEndpointsAsync(text, visibility, repo, Math.Clamp(limit, 1, 500), cancellationToken);
}
