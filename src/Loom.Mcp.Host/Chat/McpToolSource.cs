using Loom.Mcp.Host.Security;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;

namespace Loom.Mcp.Host.Chat;

/// <summary>
/// Connects to the catalogue MCP server once, and hands its tools to the agent. The agent reaches the data only through MCP,
/// at the address of the group being looked at.
/// </summary>
public sealed class McpToolSource(IOptions<CatalogueChatOptions> options, InternalCallerKey callerKey, Loom.Mcp.Host.Groups.GroupSelection? selection = null)
    : IMcpToolSource, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private McpClient? _client;
    private IReadOnlyList<AITool>? _tools;

    public async Task<IReadOnlyList<AITool>> GetToolsAsync(CancellationToken cancellationToken)
    {
        if (_tools is not null)
        {
            return _tools;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _tools ??= await LoadAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }

        _gate.Dispose();
    }

    private string Address() =>
        selection?.Current.Id is { } group && group != Loom.Mcp.Host.Groups.CatalogueGroups.DefaultId
            ? options.Value.McpUrl.TrimEnd('/') + "/" + group
            : options.Value.McpUrl;

    private async Task<IReadOnlyList<AITool>> LoadAsync(CancellationToken cancellationToken)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(Address()),
            AdditionalHeaders = new Dictionary<string, string> { [InternalCallerKey.HeaderName] = callerKey.Value },
        });
        _client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        var tools = await _client.ListToolsAsync(cancellationToken: cancellationToken);
        return [.. tools.Cast<AITool>()];
    }
}
