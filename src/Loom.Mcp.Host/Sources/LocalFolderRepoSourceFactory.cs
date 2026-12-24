using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

public sealed class LocalFolderRepoSourceFactory : IRepoSourceFactory
{
    public string Type => "Local";

    public IRepoSource Create(SourceDefinition definition)
    {
        var root = string.IsNullOrWhiteSpace(definition.Options.Root) ? definition.Catalogue.LocalRoot : definition.Options.Root;
        return new LocalFolderRepoSource(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { LocalRoot = root }));
    }
}
