using System.ComponentModel;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class SecretTools
{
    [McpServerTool(Name = "catalogue_find_secret_usage", ReadOnly = true)]
    [Description("Which Key Vault secret NAMES repos ask for (never values). One row per repo and secret, with how it was found (code, setting, reference, pipeline, helm), a confidence (certain, probable, or pattern when the name has a run-time placeholder such as {0}), the vault when the repo names exactly one, and a file count and example file. Use it to see who is affected if a secret is rotated or renamed. Names built entirely at run time are not found.")]
    public static Task<IReadOnlyList<SecretUsageHit>> FindSecretUsageAsync(
        ICatalogueReader catalogue,
        [Description("Text matched against the secret name, for example 'nalanda' or 'sql-connection'.")] string? text = null,
        [Description("Optional exact repo name to list every secret that repo uses.")] string? repo = null,
        [Description("Maximum rows, 1 to 500. Default 100.")] int limit = 100,
        CancellationToken cancellationToken = default) =>
        catalogue.FindSecretUsageAsync(text, repo, Math.Clamp(limit, 1, 500), cancellationToken);
}
