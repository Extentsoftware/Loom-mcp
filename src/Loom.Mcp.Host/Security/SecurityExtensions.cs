using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Identity.Web;

namespace Loom.Mcp.Host.Security;

/// <summary>
/// Signs people in through any OpenID Connect provider or Azure AD B2C, and can require a permission claim.
/// Browsers use the sign-in cookie. Callers of <c>/mcp</c> send a bearer token from the same provider, and the chat sends the internal key.
/// </summary>
public static class SecurityExtensions
{
    public const string McpPolicy = "LoomMcp";
    public const string InternalScheme = "LoomInternal";
    public const string TokenScheme = "LoomToken";

    private static readonly string[] OidcScopes = ["openid", "profile", "email"];

    public static bool IsAuthEnabled(this IConfiguration configuration) =>
        configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>()?.Enabled ?? false;

    public static IServiceCollection AddLoomSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<InternalCallerKey>();
        var auth = configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();
        services.AddSingleton(auth);
        if (!auth.Enabled)
        {
            return services;
        }

        services.AddSingleton(auth.IsOidc ? AddOidcSignIn(services, configuration) : AddB2CSignIn(services, configuration));
        services
            .AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, InternalKeyAuthenticationHandler>(InternalScheme, null)
            .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenHandler>(TokenScheme, null);
        services.AddMcpDiscoveryChallenge();

        // A signed-in user without the permission goes to /unauthorized. The default /Account/AccessDenied would be caught by the fallback policy and loop.
        services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, o => o.AccessDeniedPath = "/unauthorized");

        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler, EmailDomainAuthorizationHandler>();
        services.AddCascadingAuthenticationState();
        var requirements = new List<IAuthorizationRequirement>();
        if (!string.IsNullOrWhiteSpace(auth.Permission))
        {
            requirements.Add(new PermissionRequirement(auth.Permission, auth.PermissionClaim));
        }

        if (UserEmail.SplitList(auth.AllowedEmailDomains) is { Count: > 0 } domains)
        {
            requirements.Add(new EmailDomainRequirement(domains));
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(McpPolicy, p => p
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, InternalScheme, TokenScheme)
                .RequireAuthenticatedUser()
                .AddRequirements([.. requirements]))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements([.. requirements])
                .Build());

        // App Service ends TLS in front of the container. Without this the sign-in redirect would name an http address.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        return services;
    }

    private static SignInProfile AddB2CSignIn(IServiceCollection services, IConfiguration configuration)
    {
        var b2c = ResolveB2C(configuration);
        b2c.ClientSecret = ResolveClientSecret(b2c, configuration);
        services.AddSingleton(b2c);

        void ConfigureIdentity(MicrosoftIdentityOptions o)
        {
            o.ClientId = b2c.ClientId;
            o.ClientSecret = b2c.ClientSecret;
            o.Instance = b2c.Instance;
            o.Domain = b2c.Domain;
            o.SignUpSignInPolicyId = b2c.SignUpSignInPolicyId;
            o.CallbackPath = b2c.CallbackPath;
            o.ErrorPath = "/unauthorized";
            // B2C access tokens carry no scp or roles claim, and without this Identity.Web rejects a validated bearer token for lacking one.
            o.AllowWebApiToBeAuthorizedByACL = true;
        }

        // The other config tools use the code flow, which redeems the code with the client secret, and answer in the query string.
        void ConfigureWebApp(MicrosoftIdentityOptions o)
        {
            ConfigureIdentity(o);
            o.ResponseMode = "query";
            o.Events.OnRedirectToIdentityProvider = McpDiscoveryExtensions.AnswerMcpWith401;
            o.Events.OnRemoteFailure = AnswerRemoteFailure;
        }

        services
            .AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
            .AddMicrosoftIdentityWebApp(ConfigureWebApp)
            .EnableTokenAcquisitionToCallDownstreamApi()
            .AddInMemoryTokenCaches()
            .Services
            .AddAuthentication()
            .AddMicrosoftIdentityWebApi(_ => { }, ConfigureIdentity, JwtBearerDefaults.AuthenticationScheme);
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
        {
            if (!string.IsNullOrWhiteSpace(b2c.AgentClientId))
            {
                o.TokenValidationParameters.ValidAudiences = [.. (o.TokenValidationParameters.ValidAudiences ?? []).Append(o.TokenValidationParameters.ValidAudience ?? b2c.ClientId).Append(b2c.AgentClientId).Distinct()];
            }
        });

        var policyRoot = $"{b2c.Instance.TrimEnd('/')}/{b2c.Domain}/{b2c.SignUpSignInPolicyId}";
        return new SignInProfile(
            $"{policyRoot}/v2.0",
            string.IsNullOrWhiteSpace(b2c.AgentClientId) ? b2c.ClientId : b2c.AgentClientId,
            $"{policyRoot}/oauth2/v2.0/logout",
            // Without a refresh token the client must sign in again when the access token expires, after an hour by default.
            OfflineAccess: true);
    }

    private static SignInProfile AddOidcSignIn(IServiceCollection services, IConfiguration configuration)
    {
        var oidc = configuration.GetSection(OidcOptions.SectionName).Get<OidcOptions>() ?? new OidcOptions();
        if (string.IsNullOrWhiteSpace(oidc.Authority) || string.IsNullOrWhiteSpace(oidc.ClientId) || string.IsNullOrWhiteSpace(oidc.ClientSecret))
        {
            throw new InvalidOperationException("Auth is on with the Oidc provider, so Oidc:Authority, Oidc:ClientId and Oidc:ClientSecret must be set. To get back in, start with Auth__Enabled=false and use the setup token.");
        }

        var requireHttps = oidc.Authority.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        services
            .AddAuthentication(o =>
            {
                o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                o.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie()
            .AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, o =>
            {
                o.Authority = oidc.Authority;
                o.ClientId = oidc.ClientId;
                o.ClientSecret = oidc.ClientSecret;
                o.CallbackPath = oidc.CallbackPath;
                o.ResponseType = OpenIdConnectResponseType.Code;
                o.UsePkce = true;
                o.RequireHttpsMetadata = requireHttps;
                o.GetClaimsFromUserInfoEndpoint = true;
                o.Scope.Clear();
                foreach (var scope in OidcScopes)
                {
                    o.Scope.Add(scope);
                }

                o.TokenValidationParameters.NameClaimType = "name";
                o.Events.OnRedirectToIdentityProvider = McpDiscoveryExtensions.AnswerMcpWith401;
                o.Events.OnRemoteFailure = AnswerRemoteFailure;
            })
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                o.Authority = oidc.Authority;
                o.Audience = string.IsNullOrWhiteSpace(oidc.Audience) ? oidc.ClientId : oidc.Audience;
                o.RequireHttpsMetadata = requireHttps;
            });

        return new SignInProfile(oidc.Authority.TrimEnd('/'), string.IsNullOrWhiteSpace(oidc.Audience) ? oidc.ClientId : oidc.Audience, null);
    }

    private static Task AnswerRemoteFailure(RemoteFailureContext context)
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Loom.Auth");
        AuthLog.RemoteFailure(logger, context.Failure, context.Failure?.Message ?? "unknown");
        context.Response.Redirect("/auth-error");
        context.HandleResponse();
        return Task.CompletedTask;
    }

    public static IApplicationBuilder UseLoomSecurity(this IApplicationBuilder app, bool authEnabled)
    {
        if (!authEnabled)
        {
            return app;
        }

        app.UseForwardedHeaders();
        app.UseAuthentication();
        return app.UseAuthorization();
    }

    public static IEndpointRouteBuilder MapLoomSecurityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMcpDiscovery();

        // Plain HTML, not a Blazor page: the page's script is behind the same policy the user just failed.
        endpoints.MapGet("/unauthorized", () => Results.Content(
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Access denied</title></head>"
            + "<body style=\"font-family:sans-serif;text-align:center;margin-top:20vh\"><h1>Access denied</h1>"
            + "<p>You don't have permission to use Loom. Contact your administrator if you think this is a mistake.</p>"
            + "<p><a href=\"/logout\">Sign out</a></p></body></html>",
            "text/html",
            statusCode: StatusCodes.Status403Forbidden)).AllowAnonymous();

        // Anonymous on purpose: sending the user to / would challenge, and B2C single sign-on would sign them straight back in.
        endpoints.MapGet("/signed-out", () => Results.Content(
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Signed out</title></head>"
            + "<body style=\"font-family:sans-serif;text-align:center;margin-top:20vh\"><h1>You have signed out</h1>"
            + "<p><a href=\"/sign-in-again\">Sign in again</a></p></body></html>",
            "text/html")).AllowAnonymous();

        endpoints.MapGet("/auth-error", () => Results.Content(
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Sign-in failed</title></head>"
            + "<body style=\"font-family:sans-serif;text-align:center;margin-top:20vh\"><h1>Sign-in failed</h1>"
            + "<p>Something went wrong signing you in. <a href=\"/\">Try again</a>.</p></body></html>",
            "text/html",
            statusCode: StatusCodes.Status400BadRequest)).AllowAnonymous();

        // Only after an explicit sign-out: prompt=login makes B2C ask for credentials even if its own session survived the logout.
        endpoints.MapGet("/sign-in-again", () => Results.Challenge(
            new OpenIdConnectChallengeProperties { Prompt = "login", RedirectUri = "/" },
            [OpenIdConnectDefaults.AuthenticationScheme])).AllowAnonymous();

        endpoints.MapGet("/logout", async (HttpContext context, SignInProfile profile) =>
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            if (profile.EndSessionUrl is null)
            {
                return Results.Redirect("/signed-out");
            }

            var home = Uri.EscapeDataString($"{context.Request.Scheme}://{context.Request.Host}/signed-out");
            return Results.Redirect($"{profile.EndSessionUrl}?post_logout_redirect_uri={home}");
        }).AllowAnonymous();
        return endpoints;
    }

    private static string ResolveClientSecret(AzureAdB2COptions b2c, IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(b2c.ClientSecret))
        {
            return b2c.ClientSecret;
        }

        var vaultServices = new ServiceCollection().AddVault(configuration);
        using var provider = vaultServices.BuildServiceProvider();
        return B2CClientSecretResolver.Resolve(b2c, provider.GetRequiredService<ISecretVault>());
    }

    private static AzureAdB2COptions ResolveB2C(IConfiguration configuration)
    {
        var b2c = configuration.GetSection(AzureAdB2COptions.SectionName).Get<AzureAdB2COptions>() ?? new AzureAdB2COptions();
        if (string.IsNullOrWhiteSpace(b2c.ClientId))
        {
            throw new InvalidOperationException("Auth is on, so AzureAdB2C:ClientId must be set.");
        }

        if (string.IsNullOrWhiteSpace(b2c.Instance) || string.IsNullOrWhiteSpace(b2c.Domain))
        {
            throw new InvalidOperationException("Auth is on with the B2C provider, so AzureAdB2C:Instance and AzureAdB2C:Domain must be set (or use Auth:Provider = Oidc).");
        }

        b2c.Instance = LoomEnvironment.Apply(configuration, b2c.Instance, "AzureAdB2C:Instance");
        b2c.Domain = LoomEnvironment.Apply(configuration, b2c.Domain, "AzureAdB2C:Domain");
        return b2c;
    }
}
