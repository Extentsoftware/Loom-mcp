using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Makes the reader for one project's pipelines, with that project's credential on its requests.</summary>
public static class PipelineReaders
{
    public const string HttpClientName = "loom-azure-devops-pipelines";

    public static Func<CatalogueOptions, IPipelineStatusSource> From(IServiceProvider services)
    {
        var handlers = services.GetRequiredService<IHttpMessageHandlerFactory>();
        var tokens = services.GetRequiredService<IAzureDevOpsTokenProvider>();
        var logger = services.GetRequiredService<ILogger<AzureDevOpsPipelineStatusSource>>();
        return catalogue =>
        {
            var options = Microsoft.Extensions.Options.Options.Create(catalogue);
            var auth = new AzureDevOpsAuthHandler(options, tokens) { InnerHandler = handlers.CreateHandler(HttpClientName) };
            // The reader is kept while its settings stand, so its handler is made once and not rotated by the factory.
            var http = new HttpClient(auth, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(2) };
            return new AzureDevOpsPipelineStatusSource(http, options, logger);
        };
    }
}
