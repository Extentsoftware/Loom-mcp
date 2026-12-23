using System.Net;
using Loom.Mcp.Host.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Loom.Mcp.Tests.Security;

/// <summary>The same security setup, signing in through a generic OpenID Connect provider instead of B2C.</summary>
public sealed class OidcHostTests : IAsyncLifetime
{
    private WebApplication? _app;
    private HttpClient _client = null!;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private async Task StartAsync(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(settings);
        var authEnabled = builder.Configuration.IsAuthEnabled();
        builder.Services.AddLoomSecurity(builder.Configuration);
        var app = builder.Build();
        app.UseLoomSecurity(authEnabled);
        app.MapGet("/health", () => "ok").AllowAnonymous();
        app.MapGet("/mcp", () => "tools").RequireAuthorization(SecurityExtensions.McpPolicy);
        app.MapLoomSecurityEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);
        _app = app;
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(address) };
    }

    private static Dictionary<string, string?> Oidc() => new()
    {
        ["Auth:Enabled"] = "true",
        ["Auth:Provider"] = "Oidc",
        ["Oidc:Authority"] = "https://idp.example.com/tenant/",
        ["Oidc:ClientId"] = "client-1",
        ["Oidc:ClientSecret"] = "not-a-real-secret",
    };

    [Fact]
    public async Task Mcp_challenge_and_discovery_name_the_configured_authority_and_audience()
    {
        await StartAsync(Oidc());

        var challenge = await _client.GetAsync("/mcp", TestContext.Current.CancellationToken);
        var meta = await _client.GetAsync("/.well-known/oauth-protected-resource", TestContext.Current.CancellationToken);
        var body = await meta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        challenge.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        challenge.Headers.WwwAuthenticate.ToString().Should().Contain("resource_metadata=");
        meta.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("https://idp.example.com/tenant").And.Contain("client-1");
    }

    [Fact]
    public async Task A_custom_audience_is_advertised_as_the_scope()
    {
        var settings = Oidc();
        settings["Oidc:Audience"] = "api://loom";
        await StartAsync(settings);

        var body = await _client.GetStringAsync("/.well-known/oauth-protected-resource", TestContext.Current.CancellationToken);

        body.Should().Contain("api://loom");
    }

    [Fact]
    public async Task Logout_signs_out_locally_and_lands_on_the_signed_out_page()
    {
        await StartAsync(Oidc());

        var response = await _client.GetAsync("/logout", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().Should().Be("/signed-out");
    }

    [Fact]
    public async Task An_incomplete_provider_fails_at_startup_with_a_message_that_says_how_to_recover()
    {
        var settings = Oidc();
        settings["Oidc:ClientSecret"] = "";

        var act = () => StartAsync(settings);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Oidc:ClientSecret").And.Contain("Auth__Enabled=false");
    }
}
