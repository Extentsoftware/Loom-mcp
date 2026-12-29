using System.Globalization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace Loom.Mcp.Host.Security;

/// <summary>
/// Lets an MCP client find out how to sign in (RFC 9728 protected-resource metadata): a 401 from <c>/mcp</c> names the
/// metadata document, and the document names the sign-in authority and the scopes to ask for.
/// </summary>
public static class McpDiscoveryExtensions
{
    public const string MetadataPath = "/.well-known/oauth-protected-resource";

    private static readonly string[] HeaderOnly = ["header"];

    public static IServiceCollection AddMcpDiscoveryChallenge(this IServiceCollection services)
    {
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
        {
            // A personal access token is not a JWT. Leave it to its own handler instead of failing it here.
            var received = o.Events.OnMessageReceived;
            o.Events.OnMessageReceived = async context =>
            {
                await received(context);
                var header = context.Request.Headers.Authorization.ToString();
                if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && AccessTokenFormat.LooksLikeToken(header[7..].Trim()))
                {
                    context.NoResult();
                }
            };

            var previous = o.Events.OnChallenge;
            o.Events.OnChallenge = async context =>
            {
                await previous(context);
                if (context.Handled)
                {
                    return;
                }

                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = ChallengeHeader(context.Request, context.Error);
            };
        });
        return services;
    }

    public static IEndpointRouteBuilder MapMcpDiscovery(this IEndpointRouteBuilder endpoints)
    {
        foreach (var path in new[] { MetadataPath, MetadataPath + "/mcp" })
        {
            endpoints.MapGet(path, (HttpContext http, SignInProfile profile) => Results.Json(new
            {
                resource = $"{Origin(http.Request)}/mcp",
                authorization_servers = new[] { profile.Authority },
                scopes_supported = profile.OfflineAccess ? [profile.Scope, "offline_access"] : new[] { profile.Scope },
                bearer_methods_supported = HeaderOnly,
                resource_name = "Loom MCP",
            })).AllowAnonymous();
        }

        return endpoints;
    }

    /// <summary>The browser sign-in would redirect an agent to a login page it cannot use, so /mcp answers 401 instead.</summary>
    public static Task AnswerMcpWith401(RedirectContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = ChallengeHeader(context.Request, null);
        context.HandleResponse();
        return Task.CompletedTask;
    }

    private static string ChallengeHeader(HttpRequest request, string? error)
    {
        var header = string.Create(CultureInfo.InvariantCulture, $"Bearer realm=\"Loom\", resource_metadata=\"{Origin(request)}{MetadataPath}\"");
        return string.IsNullOrEmpty(error) ? header : header + string.Create(CultureInfo.InvariantCulture, $", error=\"{error}\"");
    }

    private static string Origin(HttpRequest request) => $"{request.Scheme}://{request.Host}";
}
