namespace Loom.Mcp.Host.Security;

/// <summary>The one moment a token's value exists in the clear: right after it is made.</summary>
public sealed record NewAccessToken(string Value, AccessTokenInfo Info);
