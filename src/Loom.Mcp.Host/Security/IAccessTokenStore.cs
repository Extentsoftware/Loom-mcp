namespace Loom.Mcp.Host.Security;

public interface IAccessTokenStore
{
    Task<NewAccessToken> CreateAsync(string owner, string name, TimeSpan lifetime, CancellationToken cancellationToken);

    Task<IReadOnlyList<AccessTokenInfo>> ListAsync(string owner, CancellationToken cancellationToken);

    /// <summary>Revokes one of the owner's tokens. False when it does not exist or belongs to someone else.</summary>
    Task<bool> RevokeAsync(string owner, string id, CancellationToken cancellationToken);

    /// <summary>Removes one of the owner's tokens for good, whatever its state. False when it does not exist or belongs to someone else.</summary>
    Task<bool> DeleteAsync(string owner, string id, CancellationToken cancellationToken);

    /// <summary>The token's record when the value is known, not revoked and not expired; otherwise null. Notes the use.</summary>
    Task<AccessTokenInfo?> FindActiveAsync(string tokenValue, CancellationToken cancellationToken);
}
