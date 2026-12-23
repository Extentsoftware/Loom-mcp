using System.Collections;

namespace Loom.Mcp.Host.Settings;

public static class SettingsEnvironment
{
    /// <summary>An environment variable (Catalogue__GitHub__Token) beats a saved setting, so the page shows such a setting as locked.</summary>
    public static bool IsSetByEnvironment(string key)
    {
        var name = key.Replace(":", "__", StringComparison.Ordinal);
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            if (string.Equals((string)variable.Key, name, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(variable.Value as string))
            {
                return true;
            }
        }

        return false;
    }
}
