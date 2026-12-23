using Loom.Mcp.Host.Settings;

namespace Loom.Mcp.Host.Discovery;

/// <summary>Remembers which discovery rules the stored catalogue was scanned with, so the UI can say when the rules have changed since.</summary>
public sealed class DiscoveryStamp(SettingsDatabase database, DiscoveryPlugins plugins)
{
    private const string Key = "DiscoveryFingerprint";

    public void Record(string fingerprint) => database.WriteMeta(Key, fingerprint);

    /// <summary>False when no scan has recorded a stamp yet (a catalogue from before plugins existed is not called out of date).</summary>
    public bool IsStale() => database.ReadMeta(Key) is { } stored && stored != plugins.Fingerprint();
}
