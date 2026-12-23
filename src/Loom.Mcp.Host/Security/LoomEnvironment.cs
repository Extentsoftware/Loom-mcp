using System.Globalization;

namespace Loom.Mcp.Host.Security;

/// <summary>
/// Some names carry the environment (<c>{0}</c>): the vault, the B2C tenant. The environment name comes from the setting that
/// <c>Loom:EnvironmentKey</c> points at, or from <c>Loom:Environment</c> when no key is set. It is only required when a name uses <c>{0}</c>.
/// </summary>
public static class LoomEnvironment
{
    public static string Apply(IConfiguration configuration, string format, string what)
    {
        if (!format.Contains("{0}", StringComparison.Ordinal))
        {
            return format;
        }

        var key = configuration["Loom:EnvironmentKey"];
        var settingName = string.IsNullOrWhiteSpace(key) ? "Loom:Environment" : key;
        var environment = configuration[settingName];
        if (string.IsNullOrWhiteSpace(environment))
        {
            throw new InvalidOperationException($"{what} uses an environment name ({{0}}), so the {settingName} setting must be set (for example dev or prod).");
        }

        return string.Format(CultureInfo.InvariantCulture, format, environment);
    }
}
