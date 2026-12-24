using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>A source to scan: its id, and the settings it was declared with.</summary>
public sealed record SourceDefinition(string Id, SourceOptions Options, CatalogueOptions Catalogue)
{
    /// <summary>The id given to the single source described by the older <c>Catalogue:Source</c> settings.</summary>
    public const string SingleSourceId = "default";

    /// <summary>The configured sources in id order, or the single one the older settings describe.</summary>
    public static IReadOnlyList<SourceDefinition> From(CatalogueOptions catalogue)
    {
        if (catalogue.Sources.Count == 0)
        {
            var single = new SourceOptions
            {
                Type = catalogue.Source.Trim().ToUpperInvariant() switch { "AZUREDEVOPS" => "AzureDevOps", "GITHUB" => "GitHub", _ => "Local" },
                Organization = catalogue.AzureDevOps.Organization,
                Project = catalogue.AzureDevOps.Project,
                Owner = catalogue.GitHub.Owner,
            };
            return [new SourceDefinition(SingleSourceId, single, catalogue)];
        }

        // The id becomes part of a repo's name when two sources share one, and of a page address.
        var bad = catalogue.Sources.Keys.FirstOrDefault(id => id.Contains('@', StringComparison.Ordinal) || id.Contains('/', StringComparison.Ordinal));
        return bad is null
            ? [.. catalogue.Sources.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase).SelectMany(s => Expand(s.Key, s.Value, catalogue))]
            : throw new InvalidOperationException($"Catalogue:Sources:{bad}: a source id may not contain @ or /.");
    }

    // A source that draws on a connection becomes the plain source the factories understand, one per Azure DevOps project.
    private static IEnumerable<SourceDefinition> Expand(string id, SourceOptions entry, CatalogueOptions catalogue)
    {
        if (entry.Connection.Length == 0 || !catalogue.Connections.TryGetValue(entry.Connection, out var connection))
        {
            // A missing connection leaves the type blank, so listing the source says what is wrong.
            yield return new SourceDefinition(id, entry, catalogue);
            yield break;
        }

        var picks = entry.Repositories;
        var azure = connection.Type.Equals("AzureDevOps", StringComparison.OrdinalIgnoreCase);
        // Always set, even with no token, so that a connection never borrows the server's shared one.
        var token = connection.Token.Length == 0 ? null : connection.Token;
        var secret = azure ? new CredentialOptions { Pat = token } : new CredentialOptions { Token = token };
        SourceOptions Plain() => new()
        {
            Type = connection.Type,
            Connection = entry.Connection,
            Organization = connection.Organization,
            Root = connection.Root,
            ApiUrl = connection.ApiUrl,
            Secret = secret,
        };

        if (azure)
        {
            foreach (var project in connection.Projects)
            {
                var only = picks.Where(p => p.StartsWith(project + "/", StringComparison.OrdinalIgnoreCase)).Select(p => p[(project.Length + 1)..]).ToList();
                if (picks.Count > 0 && only.Count == 0)
                {
                    continue;
                }

                var source = Plain();
                source.Project = project;
                source.Only = only;
                yield return new SourceDefinition(connection.Projects.Count == 1 ? id : $"{id}-{project}", source, catalogue);
            }

            yield break;
        }

        var plain = Plain();
        if (connection.Type.Equals("GitHub", StringComparison.OrdinalIgnoreCase))
        {
            plain.Owner = picks.Count > 0 ? string.Empty : connection.Owner;
            plain.Repositories = [.. picks.Select(p => p.Contains('/', StringComparison.Ordinal) ? p : $"{connection.Owner}/{p}")];
        }
        else
        {
            plain.Only = picks;
        }

        yield return new SourceDefinition(id, plain, catalogue);
    }

    public CredentialOptions? Credential()
    {
        if (Options.Secret is not null)
        {
            return Options.Secret;
        }

        if (string.IsNullOrWhiteSpace(Options.Credential))
        {
            return null;
        }

        // A credential with nothing set has no configuration keys at all, so it reads the same as an empty one.
        return Catalogue.Credentials.GetValueOrDefault(Options.Credential) ?? new CredentialOptions();
    }

    public string Require(string value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Catalogue:Sources:{Id}:{name} is not set.") : value;
}
