namespace Loom.Mcp.Host.Security;

/// <summary>A personal access token as listed. The secret itself is never stored, only a hash and the first few characters.</summary>
public sealed record AccessTokenInfo(
    string Id,
    string Owner,
    string Name,
    string Prefix,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ExpiresUtc,
    DateTimeOffset? LastUsedUtc,
    DateTimeOffset? RevokedUtc)
{
    public bool IsActive(DateTimeOffset now) => RevokedUtc is null && ExpiresUtc > now;
}
