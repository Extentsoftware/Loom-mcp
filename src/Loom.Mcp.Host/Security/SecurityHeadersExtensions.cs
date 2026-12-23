namespace Loom.Mcp.Host.Security;

public static class SecurityHeadersExtensions
{
    /// <summary>
    /// Headers that stop the site being framed (clickjacking on the settings page), MIME sniffing and leaking URLs to other sites.
    /// The CSP is limited to framing, base URI and plugins so it cannot break Blazor, MudBlazor or the Mermaid CDN script.
    /// </summary>
    public static IApplicationBuilder UseLoomSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), geolocation=(), microphone=(self)";
            headers["Content-Security-Policy"] = "frame-ancestors 'none'; base-uri 'self'; object-src 'none'";
            await next();
        });
    }
}
