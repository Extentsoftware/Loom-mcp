using System.ComponentModel;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Persistence;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class ServiceBusTools
{
    [McpServerTool(Name = "catalogue_get_servicebus_map", ReadOnly = true)]
    [Description("Service Bus map: channels grouping related topics and message types, with the repos that publish, consume (with subscription) or only configure them. probablePublishers name the topic only in config but publish on the bus elsewhere: likely, not proven.")]
    public static Task<IReadOnlyList<BusMapGroup>> GetServiceBusMapAsync(
        ICatalogueReader catalogue,
        [Description("Optional text matched against topic, message type, subscription or repo name.")] string? text = null,
        CancellationToken cancellationToken = default) =>
        catalogue.GetBusMapAsync(text, cancellationToken);
}
