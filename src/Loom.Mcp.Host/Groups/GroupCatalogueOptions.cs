using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Groups;

/// <summary>The catalogue settings as one group sees them: the server's credentials and provider settings, its own sources and database.</summary>
public sealed class GroupCatalogueOptions(IOptions<CatalogueOptions> server, string id) : IOptions<CatalogueOptions>
{
    // Used once the group has been removed on the settings page, until the restart that drops it.
    private readonly GroupOptions _atStartup = server.Value.Groups[id];

    public CatalogueOptions Value
    {
        get
        {
            var shared = server.Value;
            var group = shared.Groups.TryGetValue(id, out var live) && live.Sources.Count > 0 ? live : _atStartup;
            var folder = Path.GetDirectoryName(shared.DatabasePath) ?? string.Empty;
            return shared.With(
                group.Sources,
                group.ServicePrefixes.Length > 0 ? group.ServicePrefixes : shared.ServicePrefixes,
                Path.Combine(folder, "groups", id + ".db"),
                group.UseLocalBranches);
        }
    }
}
