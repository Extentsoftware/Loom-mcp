namespace Loom.Mcp.Host.Security;

/// <summary>What the rest of the host needs to know about the chosen provider: where MCP clients sign in, which scope to ask for, and where the browser sign-out goes.</summary>
public sealed record SignInProfile(string Authority, string Scope, string? EndSessionUrl);
