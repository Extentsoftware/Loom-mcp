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
            ? [.. catalogue.Sources.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase).Select(s => new SourceDefinition(s.Key, s.Value, catalogue))]
            : throw new InvalidOperationException($"Catalogue:Sources:{bad}: a source id may not contain @ or /.");
    }

    public CredentialOptions? Credential()
    {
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
