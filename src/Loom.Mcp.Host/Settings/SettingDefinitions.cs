namespace Loom.Mcp.Host.Settings;

/// <summary>Every setting the page can edit: the built-in ones plus the ones each discovery plugin declares.</summary>
public sealed class SettingDefinitions(IEnumerable<SettingDefinition> extra)
{
    public IReadOnlyList<SettingDefinition> All { get; } = [.. SettingCatalogue.Core, .. extra];

    public SettingDefinition? Find(string key) =>
        All.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase));
}
