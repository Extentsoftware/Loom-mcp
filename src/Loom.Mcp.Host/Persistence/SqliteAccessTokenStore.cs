using System.Globalization;
using Dapper;
using Loom.Mcp.Host.Persistence.Mapping;
using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Security;

namespace Loom.Mcp.Host.Persistence;

public sealed class SqliteAccessTokenStore(SqliteConnectionFactory connections, TimeProvider clock) : IAccessTokenStore
{
    private const string Columns = "Id, Owner, Name, Prefix, CreatedUtc, ExpiresUtc, LastUsedUtc, RevokedUtc";

    /// <summary>A use is written at most this often, so a busy agent does not write on every call.</summary>
    private static readonly TimeSpan UseRecordedEvery = TimeSpan.FromMinutes(5);

    public async Task<NewAccessToken> CreateAsync(string owner, string name, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var value = AccessTokenFormat.Generate();
        var now = clock.GetUtcNow();
        var info = new AccessTokenInfo(Guid.NewGuid().ToString("N")[..12], owner, name, AccessTokenFormat.Display(value), now, now + lifetime, null, null);
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO AccessTokens (Id, Owner, Name, Prefix, TokenHash, CreatedUtc, ExpiresUtc) VALUES (@Id, @Owner, @Name, @Prefix, @hash, @created, @expires)",
            new { info.Id, info.Owner, info.Name, info.Prefix, hash = AccessTokenFormat.Hash(value), created = Text(info.CreatedUtc), expires = Text(info.ExpiresUtc) },
            cancellationToken: cancellationToken));
        return new NewAccessToken(value, info);
    }

    public async Task<IReadOnlyList<AccessTokenInfo>> ListAsync(string owner, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<AccessTokenRow>(new CommandDefinition(
            $"SELECT {Columns} FROM AccessTokens WHERE Owner = @owner COLLATE NOCASE ORDER BY CreatedUtc DESC", new { owner }, cancellationToken: cancellationToken));
        return [.. rows.Select(r => r.ToInfo())];
    }

    public async Task<bool> RevokeAsync(string owner, string id, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var changed = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE AccessTokens SET RevokedUtc = @now WHERE Id = @id AND Owner = @owner COLLATE NOCASE AND RevokedUtc IS NULL",
            new { now = Text(clock.GetUtcNow()), id, owner }, cancellationToken: cancellationToken));
        return changed > 0;
    }

    public async Task<bool> DeleteAsync(string owner, string id, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var changed = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM AccessTokens WHERE Id = @id AND Owner = @owner COLLATE NOCASE", new { id, owner }, cancellationToken: cancellationToken));
        return changed > 0;
    }

    public async Task<AccessTokenInfo?> FindActiveAsync(string tokenValue, CancellationToken cancellationToken)
    {
        if (!AccessTokenFormat.LooksLikeToken(tokenValue))
        {
            return null;
        }

        await using var connection = await connections.OpenAsync(cancellationToken);
        var row = await connection.QueryFirstOrDefaultAsync<AccessTokenRow>(new CommandDefinition(
            $"SELECT {Columns} FROM AccessTokens WHERE TokenHash = @hash", new { hash = AccessTokenFormat.Hash(tokenValue) }, cancellationToken: cancellationToken));
        var info = row?.ToInfo();
        var now = clock.GetUtcNow();
        if (info is null || !info.IsActive(now))
        {
            return null;
        }

        if (info.LastUsedUtc is null || now - info.LastUsedUtc > UseRecordedEvery)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE AccessTokens SET LastUsedUtc = @now WHERE Id = @id", new { now = Text(now), id = info.Id }, cancellationToken: cancellationToken));
        }

        return info;
    }

    private static string Text(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);
}
