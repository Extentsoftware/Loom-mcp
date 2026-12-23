using Microsoft.AspNetCore.Authorization;

namespace Loom.Mcp.Host.Security;

public sealed class EmailDomainRequirement(IReadOnlyList<string> domains) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Domains { get; } = [.. domains.Select(d => d.TrimStart('@').ToUpperInvariant())];
}
