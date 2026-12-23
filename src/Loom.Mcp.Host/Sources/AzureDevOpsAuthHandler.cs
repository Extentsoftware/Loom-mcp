using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Stamps each request with a fresh credential, so parallel downloads never share a mutable header.</summary>
public sealed class AzureDevOpsAuthHandler(IOptions<CatalogueOptions> options, IAzureDevOpsTokenProvider tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = await AzureDevOpsAuth.ResolveAsync(options.Value.AzureDevOps, tokens, cancellationToken);
        return await base.SendAsync(request, cancellationToken);
    }
}
