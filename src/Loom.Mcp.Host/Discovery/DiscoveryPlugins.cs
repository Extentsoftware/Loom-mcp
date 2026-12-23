using System.Security.Cryptography;
using System.Text;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Host.Settings;

namespace Loom.Mcp.Host.Discovery;

/// <summary>
/// The discovery plugins and their saved settings. Each plugin has an Enabled switch and its own options under
/// <c>Discovery:{id}:...</c>. A scan asks for <see cref="Active"/> once at its start, so a change never reaches a scan already running.
/// </summary>
public sealed class DiscoveryPlugins(IEnumerable<IFactExtractor> extractors, IConfiguration configuration)
{
    private readonly IReadOnlyList<IFactExtractor> _all = [.. extractors];

    public IReadOnlyList<ExtractorInfo> Infos => [.. _all.OfType<IDiscoveryPlugin>().Select(p => p.Info)];

    public static string KeyFor(string pluginId, string option) => $"Discovery:{pluginId}:{option}";

    public bool IsEnabled(ExtractorInfo info) =>
        !info.CanDisable || !bool.TryParse(configuration[KeyFor(info.Id, "Enabled")], out var enabled) || enabled;

    public ExtractorSettings SettingsFor(ExtractorInfo info) =>
        new(info.Options.ToDictionary(o => o.Key, o => configuration[KeyFor(info.Id, o.Key)] ?? string.Empty));

    /// <summary>The extractors to run, in registration order, with their saved options applied. Extractors that are not plugins always run.</summary>
    public IReadOnlyList<IFactExtractor> Active() =>
        [.. _all.Select(e => e is IDiscoveryPlugin plugin
            ? (IsEnabled(plugin.Info) ? plugin.Configure(SettingsFor(plugin.Info)) : null)
            : e).OfType<IFactExtractor>()];

    /// <summary>One plugin with its saved options, whether or not it is switched on, for trying it out.</summary>
    public IFactExtractor? Configured(string pluginId) =>
        _all.OfType<IDiscoveryPlugin>().FirstOrDefault(p => string.Equals(p.Info.Id, pluginId, StringComparison.OrdinalIgnoreCase)) is { } plugin
            ? plugin.Configure(SettingsFor(plugin.Info))
            : null;

    public IReadOnlyList<SettingDefinition> Definitions() =>
    [
        .. Infos.SelectMany(info => Describe(info)),
    ];

    /// <summary>A short hash of which plugins are on and how they are tuned. A catalogue scanned under another value is out of date.</summary>
    public string Fingerprint()
    {
        var text = new StringBuilder();
        foreach (var info in Infos.OrderBy(i => i.Id, StringComparer.Ordinal))
        {
            text.Append(info.Id).Append('=').Append(IsEnabled(info));
            foreach (var option in info.Options.OrderBy(o => o.Key, StringComparer.Ordinal))
            {
                text.Append('|').Append(option.Key).Append('=').Append(configuration[KeyFor(info.Id, option.Key)] ?? string.Empty);
            }

            text.Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }

    private static IEnumerable<SettingDefinition> Describe(ExtractorInfo info)
    {
        var group = $"Discovery: {info.Name}";
        if (info.CanDisable)
        {
            yield return new SettingDefinition(KeyFor(info.Id, "Enabled"), group, "Enabled", info.Description + " On unless switched off.", SettingKind.Bool, Default: "true");
        }

        foreach (var option in info.Options)
        {
            yield return new SettingDefinition(KeyFor(info.Id, option.Key), group, option.Label, option.Help, option.Kind switch
            {
                ExtractorOptionKind.Number => SettingKind.Number,
                ExtractorOptionKind.List => SettingKind.List,
                ExtractorOptionKind.Patterns => SettingKind.Patterns,
                _ => SettingKind.Text,
            });
        }
    }
}
