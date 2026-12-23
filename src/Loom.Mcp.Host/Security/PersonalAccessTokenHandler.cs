using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Security;

/// <summary>
/// Accepts <c>Authorization: Bearer loom_pat_...</c> on <c>/mcp</c>. Anything else is left to the provider's bearer handler. A holder gets the owner's email and,
/// when a permission is required, that permission: the owner had to pass the same checks to create the token, and an owner who loses access can revoke it.
/// </summary>
public sealed class PersonalAccessTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AuthOptions auth,
    IServiceProvider services) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!auth.PersonalTokens || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var value = header["Bearer ".Length..].Trim();
        if (!AccessTokenFormat.LooksLikeToken(value) || services.GetService<IAccessTokenStore>() is not { } store)
        {
            return AuthenticateResult.NoResult();
        }

        var token = await store.FindActiveAsync(value, Context.RequestAborted);
        if (token is null)
        {
            return AuthenticateResult.Fail("The access token is unknown, revoked or expired.");
        }

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, token.Owner), new(ClaimTypes.Name, token.Owner), new(ClaimTypes.Email, token.Owner), new("email", token.Owner), new("loom_token_id", token.Id) };
        if (!string.IsNullOrWhiteSpace(auth.Permission))
        {
            claims.Add(new Claim(auth.PermissionClaim, auth.Permission));
        }

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name));
    }
}
