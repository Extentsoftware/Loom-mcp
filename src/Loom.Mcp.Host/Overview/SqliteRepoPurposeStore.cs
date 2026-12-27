using System.Globalization;
using Dapper;
using Loom.Mcp.Host.Persistence;

namespace Loom.Mcp.Host.Overview;

public sealed class SqliteRepoPurposeStore(SqliteConnectionFactory connections) : IRepoPurposeStore
{
    public async Task<(string FactsHash, string Purpose)?> GetAsync(string repo, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string, string)>(new CommandDefinition(
            "SELECT FactsHash, Purpose FROM RepoPurposes WHERE Repo = @repo", new { repo }, cancellationToken: cancellationToken));
        var found = rows.AsList();
        return found.Count == 0 ? null : found[0];
    }

    public async Task SaveAsync(string repo, string factsHash, string purpose, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT OR REPLACE INTO RepoPurposes (Repo, FactsHash, Purpose, CreatedAt) VALUES (@repo, @factsHash, @purpose, @createdAt)",
            new { repo, factsHash, purpose, createdAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
            cancellationToken: cancellationToken));
    }
}
