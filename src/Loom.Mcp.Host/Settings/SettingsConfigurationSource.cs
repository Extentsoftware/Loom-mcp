using Microsoft.Extensions.Configuration;

namespace Loom.Mcp.Host.Settings;

/// <summary>Layers the saved settings over appsettings. The configuration manager may build a source more than once, so it hands back the same provider.</summary>
public sealed class SettingsConfigurationSource(SettingsDatabase database, SettingsProtector protector) : IConfigurationSource
{
    public SettingsConfigurationProvider Provider { get; } = new(database, protector);

    public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider;
}
