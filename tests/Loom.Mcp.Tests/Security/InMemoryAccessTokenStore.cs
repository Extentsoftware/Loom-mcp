using Loom.Mcp.Host.Security;

namespace Loom.Mcp.Tests.Security;

/// <summary>A stand-in for host tests that only need the bearer handler, not the database.</summary>
internal sealed class InMemoryAccessTokenStore : IAccessTokenStore
{
    private readonly Dictionary<string, (NewAccessToken Token, bool Revoked)> _tokens = [];

    public Task<NewAccessToken> CreateAsync(string owner, string name, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var value = AccessTokenFormat.Generate();
        var now = DateTimeOffset.UtcNow;
        var made = new NewAccessToken(value, new AccessTokenInfo(Guid.NewGuid().ToString("N")[..12], owner, name, AccessTokenFormat.Display(value), now, now + lifetime, null, null));
        _tokens[value] = (made, false);
        return Task.FromResult(made);
    }

    public Task<IReadOnlyList<AccessTokenInfo>> ListAsync(string owner, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AccessTokenInfo>>([.. _tokens.Values.Select(t => t.Token.Info).Where(i => i.Owner == owner)]);

    public Task<bool> RevokeAsync(string owner, string id, CancellationToken cancellationToken)
    {
        var entry = _tokens.FirstOrDefault(t => t.Value.Token.Info.Id == id && t.Value.Token.Info.Owner == owner);
        if (entry.Key is null)
        {
            return Task.FromResult(false);
        }

        _tokens[entry.Key] = (entry.Value.Token, true);
        return Task.FromResult(true);
    }

    public Task<bool> DeleteAsync(string owner, string id, CancellationToken cancellationToken)
    {
        var entry = _tokens.FirstOrDefault(t => t.Value.Token.Info.Id == id && t.Value.Token.Info.Owner == owner);
        return Task.FromResult(entry.Key is not null && _tokens.Remove(entry.Key));
    }

    public Task<AccessTokenInfo?> FindActiveAsync(string tokenValue, CancellationToken cancellationToken) =>
        Task.FromResult(_tokens.TryGetValue(tokenValue, out var entry) && !entry.Revoked && entry.Token.Info.IsActive(DateTimeOffset.UtcNow) ? entry.Token.Info : null);
}
