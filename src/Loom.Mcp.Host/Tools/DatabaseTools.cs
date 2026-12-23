using System.ComponentModel;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class DatabaseTools
{
    [McpServerTool(Name = "catalogue_find_database_usage", ReadOnly = true)]
    [Description("Which repos use a database, table or stored procedure. Operations: connects, read, write, exec (stored procedure call), owns (the db-* repo whose migrations create it). One row per repo, object and operation, with a file count and example file.")]
    public static Task<IReadOnlyList<DbUsageHit>> FindDatabaseUsageAsync(
        ICatalogueReader catalogue,
        [Description("Text matched against the object name, for example 'account.Users' or 'GetUsersByCommunity'.")] string? text = null,
        [Description("Optional exact repo name to see everything that repo touches.")] string? repo = null,
        [Description("Maximum rows, 1 to 500. Default 100.")] int limit = 100,
        CancellationToken cancellationToken = default) =>
        catalogue.FindDbUsageAsync(text, repo, Math.Clamp(limit, 1, 500), cancellationToken);
}
