using Microsoft.AspNetCore.Authorization;

namespace Loom.Mcp.Host.Security;

public sealed class EmailDomainAuthorizationHandler : AuthorizationHandler<EmailDomainRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, EmailDomainRequirement requirement)
    {
        // The chat calls /mcp with the internal key and has no email: it is this host talking to itself.
        if (context.User.Identities.Any(i => i.AuthenticationType == SecurityExtensions.InternalScheme))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var email = UserEmail.Find(context.User);
        var at = email?.LastIndexOf('@') ?? -1;
        if (email is not null && at >= 0 && requirement.Domains.Contains(email[(at + 1)..].ToUpperInvariant()))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
