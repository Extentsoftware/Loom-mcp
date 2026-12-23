using System.Globalization;
using Loom.Mcp.Host.Persistence;
using Dapper;

namespace Loom.Mcp.Host.Readme;

public sealed class SqliteReadmeBriefStore(SqliteConnectionFactory connections) : IReadmeBriefStore
{
    public async Task<string?> GetAsync(string repo, string textHash, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            "SELECT Brief FROM ReadmeBriefs WHERE Repo = @repo AND TextHash = @textHash", new { repo, textHash }, cancellationToken: cancellationToken));
    }

    public async Task SaveAsync(string repo, string textHash, string brief, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT OR REPLACE INTO ReadmeBriefs (Repo, TextHash, Brief, CreatedAt) VALUES (@repo, @textHash, @brief, @createdAt)",
            new { repo, textHash, brief, createdAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
            cancellationToken: cancellationToken));
    }
}
