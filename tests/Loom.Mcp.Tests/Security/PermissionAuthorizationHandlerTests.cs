using System.Security.Claims;
using Loom.Mcp.Host.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;

namespace Loom.Mcp.Tests.Security;

public sealed class PermissionAuthorizationHandlerTests
{
    private static async Task<bool> EvaluateAsync(ClaimsPrincipal user, string required)
    {
        var requirement = new PermissionRequirement(required);
        var context = new AuthorizationHandlerContext([requirement], user, null);
        await new PermissionAuthorizationHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    private static ClaimsPrincipal Signed(params string[] permissions) =>
        new(new ClaimsIdentity(permissions.Select(p => new Claim(PermissionRequirement.DefaultClaimType, p)), "test"));

    [Fact]
    public async Task A_user_holding_the_permission_succeeds() =>
        (await EvaluateAsync(Signed("admin:admin-site"), "admin:admin-site")).Should().BeTrue();

    [Fact]
    public async Task The_permission_is_found_among_several_claims() =>
        (await EvaluateAsync(Signed("crm:read", "admin:admin-site", "x:y"), "admin:admin-site")).Should().BeTrue();

    [Fact]
    public async Task The_comparison_ignores_case() =>
        (await EvaluateAsync(Signed("Admin:Admin-Site"), "admin:admin-site")).Should().BeTrue();

    [Fact]
    public async Task A_user_without_the_permission_does_not_succeed() =>
        (await EvaluateAsync(Signed("crm:read"), "admin:admin-site")).Should().BeFalse();

    [Fact]
    public async Task An_unauthenticated_user_does_not_succeed()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(PermissionRequirement.DefaultClaimType, "admin:admin-site")]));

        (await EvaluateAsync(anonymous, "admin:admin-site")).Should().BeFalse();
    }
}
