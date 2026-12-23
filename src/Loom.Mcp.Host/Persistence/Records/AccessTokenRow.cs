namespace Loom.Mcp.Host.Persistence.Records;

internal sealed record AccessTokenRow(string Id, string Owner, string Name, string Prefix, string CreatedUtc, string ExpiresUtc, string? LastUsedUtc, string? RevokedUtc);
