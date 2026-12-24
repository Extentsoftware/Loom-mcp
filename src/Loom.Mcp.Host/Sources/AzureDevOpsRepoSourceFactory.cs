using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>One Azure DevOps project per source, each with its own credential.</summary>
public sealed class AzureDevOpsRepoSourceFactory(IHttpMessageHandlerFactory handlers, IAzureDevOpsTokenProvider tokens) : IRepoSourceFactory
{
    public const string HttpClientName = "loom-azure-devops-repos";

    public string Type => "AzureDevOps";

    public IRepoSource Create(SourceDefinition definition)
    {
        var options = Microsoft.Extensions.Options.Options.Create(OptionsFor(definition));
        var auth = new AzureDevOpsAuthHandler(options, tokens) { InnerHandler = handlers.CreateHandler(HttpClientName) };
        // The inner handler is pooled by the factory, so the client must not dispose it.
        return new AzureDevOpsRepoSource(new HttpClient(auth, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(15) }, options);
    }

    internal static CatalogueOptions OptionsFor(SourceDefinition definition)
    {
        var shared = definition.Catalogue.AzureDevOps;
        var source = definition.Options;
        var credential = definition.Credential();
        var organization = string.IsNullOrWhiteSpace(source.Organization) && source.Connection.Length == 0 ? shared.Organization : source.Organization;
        return new CatalogueOptions
        {
            AzureDevOps = new AzureDevOpsOptions
            {
                Organization = definition.Require(organization, "Organization"),
                Project = definition.Require(source.Project, "Project"),
                Pat = credential is null ? shared.Pat : credential.Pat,
                Token = credential is null ? shared.Token : credential.Token,
                MaxAttempts = shared.MaxAttempts,
                RetryDelayMilliseconds = shared.RetryDelayMilliseconds,
            },
        };
    }
}
