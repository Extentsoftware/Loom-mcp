namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// An extractor that describes itself, so it can be switched off and tuned from the settings page.
/// <see cref="Configure"/> returns an instance with the saved options baked in. Extractors run in parallel over repos, so
/// options are never changed on a shared instance.
/// </summary>
public interface IDiscoveryPlugin : IFactExtractor
{
    ExtractorInfo Info { get; }

    IFactExtractor Configure(ExtractorSettings settings) => this;
}
