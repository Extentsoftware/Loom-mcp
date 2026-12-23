using Microsoft.Extensions.Configuration;

namespace Loom.Mcp.Host.Settings;

public sealed class SettingsConfigurationProvider(SettingsDatabase database, SettingsProtector protector) : ConfigurationProvider
{
    public override void Load()
    {
        database.EnsureSchema();
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in database.ReadAll())
        {
            // An environment variable always wins, even though this provider is added last.
            if (SettingsEnvironment.IsSetByEnvironment(row.Key))
            {
                continue;
            }

            var value = row.Secret ? protector.TryUnprotect(row.Value) : row.Value;
            if (value is not null)
            {
                data[row.Key] = value;
            }
        }

        Data = data;
    }

    public void Refresh()
    {
        Load();
        OnReload();
    }
}
