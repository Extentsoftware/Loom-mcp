using Microsoft.AspNetCore.Authorization;

namespace Loom.Mcp.Host.Security;

public sealed class PermissionRequirement(string value, string claimType = PermissionRequirement.DefaultClaimType) : IAuthorizationRequirement
{
    public const string DefaultClaimType = "permissions";

    public string Value { get; } = value;

    public string ClaimType { get; } = claimType;
}
