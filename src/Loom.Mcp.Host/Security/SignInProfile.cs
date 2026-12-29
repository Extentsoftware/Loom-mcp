namespace Loom.Mcp.Host.Security;

/// <summary>What the rest of the host needs to know about the chosen provider: where MCP clients sign in, which scope to ask for, and where the browser sign-out goes.</summary>
/// <param name="OfflineAccess">Whether to ask for <c>offline_access</c> too, so the client gets a refresh token.</param>
public sealed record SignInProfile(string Authority, string Scope, string? EndSessionUrl, bool OfflineAccess = false);
