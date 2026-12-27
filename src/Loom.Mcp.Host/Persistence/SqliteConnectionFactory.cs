using Loom.Mcp.Host.Options;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Persistence;

public sealed class SqliteConnectionFactory(IOptions<CatalogueOptions> options)
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = options.Value.DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared,
    }.ToString();

    // Columns a database made by an earlier version does not have yet.
    private static readonly (string Table, string Column, string Type)[] AddedColumns =
    [
        ("Repos", "ReadmeText", "TEXT NULL"),
        ("Repos", "SourceId", "TEXT NULL"),
        ("Repos", "ShortName", "TEXT NULL"),
        ("Endpoints", "Line", "INTEGER NOT NULL DEFAULT 0"),
        ("ServiceLinks", "Line", "INTEGER NOT NULL DEFAULT 0"),
        ("ServiceLinks", "ResolvedBy", "TEXT NULL"),
        ("ServiceLinks", "Candidates", "TEXT NULL"),
        ("ClientCalls", "TargetConfidence", "TEXT NULL"),
        ("Packages", "Ecosystem", "TEXT NOT NULL DEFAULT 'nuget'"),
    ];

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    public async Task InitialiseAsync(CancellationToken cancellationToken)
    {
        // On App Service the persistent /home share is mounted empty, so the folder has to be made before SQLite can create the file.
        var folder = Path.GetDirectoryName(Path.GetFullPath(options.Value.DatabasePath));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        await using var connection = await OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(CatalogueSchema.CreateAll, cancellationToken: cancellationToken));
        foreach (var (table, column, type) in AddedColumns)
        {
            var found = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                "SELECT COUNT(*) FROM pragma_table_info(@table) WHERE name = @column COLLATE NOCASE", new { table, column }, cancellationToken: cancellationToken));
            if (found == 0)
            {
                await connection.ExecuteAsync(new CommandDefinition($"ALTER TABLE {table} ADD COLUMN {column} {type}", cancellationToken: cancellationToken));
            }
        }
    }
}
