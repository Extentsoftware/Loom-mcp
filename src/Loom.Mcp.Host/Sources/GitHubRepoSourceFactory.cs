using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>One GitHub organisation or user per source, or a hand-picked list of repositories.</summary>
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
        var connected = source.Connection.Length > 0;
        var apiUrl = !string.IsNullOrWhiteSpace(source.ApiUrl) ? source.ApiUrl : connected ? new GitHubOptions().ApiUrl : shared.ApiUrl;
        var credential = definition.Credential();
        string? token;
        if (connected)
        {
            // No token means public repos only, which is what a connection without one asks for.
            token = credential?.Token;
        }
        else if (credential is not null)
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

        if (source.Repositories.Count > 0 && !string.IsNullOrWhiteSpace(source.Owner))
        {
            throw new InvalidOperationException($"Catalogue:Sources:{definition.Id} has both Owner and Repositories. Set one.");
        }

        return new CatalogueOptions
        {
            GitHub = new GitHubOptions
            {
                Owner = source.Repositories.Count > 0 ? string.Empty : definition.Require(source.Owner, "Owner"),
                Repositories = source.Repositories,
                Token = token,
                ApiUrl = apiUrl,
                MaxAttempts = shared.MaxAttempts,
                RetryDelayMilliseconds = shared.RetryDelayMilliseconds,
            },
        };
    }
}
