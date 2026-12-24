using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>One GitHub organisation or user per source.</summary>
public sealed class GitHubRepoSourceFactory(IHttpClientFactory clients) : IRepoSourceFactory
{
    public const string HttpClientName = "loom-github-repos";

    public string Type => "GitHub";

    public IRepoSource Create(SourceDefinition definition) =>
        new GitHubRepoSource(clients.CreateClient(HttpClientName), Microsoft.Extensions.Options.Options.Create(OptionsFor(definition)));

    internal static CatalogueOptions OptionsFor(SourceDefinition definition)
    {
        var shared = definition.Catalogue.GitHub;
        var source = definition.Options;
        var apiUrl = string.IsNullOrWhiteSpace(source.ApiUrl) ? shared.ApiUrl : source.ApiUrl;
        var credential = definition.Credential();
        string? token;
        if (credential is not null)
        {
            // Without its token a named credential would silently list public repos only.
            token = string.IsNullOrWhiteSpace(credential.Token)
                ? throw new InvalidOperationException($"Catalogue:Sources:{definition.Id} names the credential {source.Credential}, but Catalogue:Credentials:{source.Credential}:Token is not set.")
                : credential.Token;
        }
        else
        {
            // The shared token goes only to the server it was entered for.
            token = string.Equals(apiUrl.TrimEnd('/'), shared.ApiUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) ? shared.Token : null;
        }

        return new CatalogueOptions
        {
            GitHub = new GitHubOptions
            {
                Owner = definition.Require(source.Owner, "Owner"),
                Token = token,
                ApiUrl = apiUrl,
                MaxAttempts = shared.MaxAttempts,
                RetryDelayMilliseconds = shared.RetryDelayMilliseconds,
            },
        };
    }
}
