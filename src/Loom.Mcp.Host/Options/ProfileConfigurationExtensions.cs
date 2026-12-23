using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;

namespace Loom.Mcp.Host.Options;

public static class ProfileConfigurationExtensions
{
    /// <summary>
    /// Adds <c>profiles/{name}.json</c> from the app folder. It is inserted after appsettings so that environment variables,
    /// user secrets and the settings page still override it.
    /// </summary>
    public static void AddProfile(this ConfigurationManager configuration, string name)
    {
        if (name.Any(c => !char.IsLetterOrDigit(c) && c is not ('-' or '_')))
        {
            throw new InvalidOperationException($"Loom:Profile \"{name}\" may only contain letters, digits, - and _.");
        }

        var path = Path.Combine(AppContext.BaseDirectory, "profiles", $"{name}.json");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"Loom:Profile is \"{name}\" but {path} does not exist.");
        }

        var sources = ((IConfigurationBuilder)configuration).Sources;
        var lastJson = sources.Select((s, i) => (s, i)).LastOrDefault(x => x.s is JsonConfigurationSource).i;
        var source = new JsonConfigurationSource { Path = Path.GetFileName(path), Optional = false, ReloadOnChange = false, FileProvider = new PhysicalFileProvider(Path.GetDirectoryName(path)!) };
        sources.Insert(lastJson + 1, source);
    }
}
