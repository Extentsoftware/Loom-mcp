using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using System.Net;
using Loom.Mcp.Host.Chat;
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
using ModelContextProtocol.Server;

namespace Loom.Mcp.Tests.Security;

/// <summary>Runs the real security setup on a real Kestrel host, with stand-in endpoints where the MCP and chat endpoints would be.</summary>
public sealed class SecurityHostTests : IAsyncLifetime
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

    private async Task StartAsync(Dictionary<string, string?> settings, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(settings);
        var authEnabled = builder.Configuration.IsAuthEnabled();
        builder.Services.AddLoomSecurity(builder.Configuration);
        configure?.Invoke(builder.Services);
        builder.Services.AddMcpServer().WithHttpTransport().WithTools([McpServerTool.Create(() => "pong", new McpServerToolCreateOptions { Name = "ping" })]);

        var app = builder.Build();
        app.UseLoomSecurity(authEnabled);
        app.MapGet("/health", () => "ok").AllowAnonymous();
        var mcp = app.MapGet("/mcp-standin", () => "tools");
        var realMcp = app.MapMcp("/mcp");
        if (authEnabled)
        {
            mcp.RequireAuthorization(SecurityExtensions.McpPolicy);
            realMcp.RequireAuthorization(SecurityExtensions.McpPolicy);
            app.MapLoomSecurityEndpoints();
        }

        await app.StartAsync(TestContext.Current.CancellationToken);
        _app = app;
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(address) };
    }

    private static Dictionary<string, string?> Enabled() => new()
    {
        ["Auth:Enabled"] = "true",
        ["Auth:Provider"] = "B2C",
        ["AzureAdB2C:Instance"] = "https://contoso.b2clogin.com/",
        ["AzureAdB2C:Domain"] = "contoso.onmicrosoft.com",
        ["AzureAdB2C:ClientId"] = "00000000-0000-0000-0000-000000000001",
        ["AzureAdB2C:ClientSecret"] = "not-a-real-secret",
    };

    [Fact]
    public async Task Mcp_challenge_names_the_metadata_document_and_the_document_is_open()
    {
        await StartAsync(new Dictionary<string, string?>
        {
            ["Auth:Enabled"] = "true",
            ["Auth:Provider"] = "Oidc",
            ["Oidc:Authority"] = "http://127.0.0.1:9/",
            ["Oidc:ClientId"] = "00000000-0000-0000-0000-000000000001",
            ["Oidc:ClientSecret"] = "not-a-real-secret",
        },
        services =>
        {
            // No network: both handlers get a fixed copy of the provider metadata instead of fetching it.
            var metadata = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration { Issuer = "http://127.0.0.1:9/", AuthorizationEndpoint = "http://127.0.0.1:9/authorize" });
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o => o.ConfigurationManager = metadata);
            services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, o => o.ConfigurationManager = metadata);
        });

        var challenge = await _client.PostAsync("/mcp", new StringContent("{}"), TestContext.Current.CancellationToken);
        var meta = await _client.GetAsync("/.well-known/oauth-protected-resource", TestContext.Current.CancellationToken);
        var body = await meta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        challenge.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        challenge.Headers.WwwAuthenticate.ToString().Should().Contain("resource_metadata=\"" + _client.BaseAddress + ".well-known/oauth-protected-resource\"");
        meta.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("127.0.0.1:9").And.Contain("00000000-0000-0000-0000-000000000001").And.Contain("/mcp");
        body.Should().NotContain("offline_access", "some OpenID Connect providers reject a scope they do not know");
    }

    [Fact]
    public async Task An_agent_client_id_is_accepted_as_a_token_audience_and_advertised_as_the_scope()
    {
        var settings = Enabled();
        settings["AzureAdB2C:AgentClientId"] = "00000000-0000-0000-0000-0000000000a9";
        await StartAsync(settings);

        var jwt = _app!.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>>().Get("Bearer");
        var meta = await _client.GetStringAsync("/.well-known/oauth-protected-resource", TestContext.Current.CancellationToken);

        jwt.TokenValidationParameters.ValidAudiences.Should().Contain(["00000000-0000-0000-0000-000000000001", "00000000-0000-0000-0000-0000000000a9"]);
        meta.Should().Contain("scopes_supported\":[\"00000000-0000-0000-0000-0000000000a9\",\"offline_access\"]");
    }

    [Fact]
    public async Task With_auth_off_the_mcp_endpoint_is_open()
    {
        await StartAsync(new() { ["Auth:Enabled"] = "false" });

        var response = await _client.GetAsync("/mcp-standin", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task With_auth_on_the_mcp_endpoint_rejects_a_caller_with_no_credentials()
    {
        await StartAsync(Enabled());

        var response = await _client.GetAsync("/mcp-standin", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle(h => h.Scheme == "Bearer");
    }

    [Fact]
    public async Task With_auth_on_the_mcp_endpoint_rejects_an_unsigned_bearer_token()
    {
        await StartAsync(Enabled());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp-standin");
        request.Headers.Authorization = new("Bearer", "not.a.token");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task With_auth_on_the_chat_loopback_key_opens_the_mcp_endpoint()
    {
        await StartAsync(Enabled());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp-standin");
        request.Headers.Add(InternalCallerKey.HeaderName, _app!.Services.GetRequiredService<InternalCallerKey>().Value);

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task With_auth_on_a_wrong_loopback_key_is_rejected()
    {
        await StartAsync(Enabled());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp-standin");
        request.Headers.Add(InternalCallerKey.HeaderName, "guess");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_signed_out_page_is_open_to_anyone_so_sign_out_does_not_sign_straight_back_in()
    {
        await StartAsync(Enabled());

        var response = await _client.GetAsync("/signed-out", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("signed out");
    }

    [Fact]
    public async Task Health_stays_anonymous_with_auth_on()
    {
        await StartAsync(Enabled());

        var response = await _client.GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }


    [Fact]
    public async Task With_auth_on_the_chat_can_list_tools_through_the_real_mcp_client()
    {
        await StartAsync(Enabled());
        var key = _app!.Services.GetRequiredService<InternalCallerKey>();
        var chat = Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { McpUrl = new Uri(_client.BaseAddress!, "/mcp").ToString() });
        await using var source = new McpToolSource(chat, key);

        var act = () => source.GetToolsAsync(TestContext.Current.CancellationToken);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task With_auth_on_a_chat_holding_the_wrong_key_cannot_connect()
    {
        await StartAsync(Enabled());
        var chat = Microsoft.Extensions.Options.Options.Create(new CatalogueChatOptions { McpUrl = new Uri(_client.BaseAddress!, "/mcp").ToString() });
        await using var source = new McpToolSource(chat, new InternalCallerKey());

        var act = () => source.GetToolsAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<Exception>();
    }
    [Fact]
    public void Auth_on_without_a_client_id_stops_the_host_starting()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:Enabled"] = "true", ["Auth:Provider"] = "B2C", ["AzureAdB2C:ClientId"] = "" });

        var act = () => builder.Services.AddLoomSecurity(builder.Configuration);

        act.Should().Throw<InvalidOperationException>().WithMessage("*ClientId*");
    }

    [Fact]
    public void A_b2c_name_with_an_environment_placeholder_needs_the_environment_setting()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Enabled"] = "true",
            ["Auth:Provider"] = "B2C",
            ["AzureAdB2C:Instance"] = "https://contoso{0}.b2clogin.com/",
            ["AzureAdB2C:Domain"] = "contoso{0}.onmicrosoft.com",
            ["AzureAdB2C:ClientId"] = "x",
            ["AzureAdB2C:ClientSecret"] = "y",
        });

        var act = () => builder.Services.AddLoomSecurity(builder.Configuration);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Loom:Environment*");
    }

    [Fact]
    public void The_environment_name_can_come_from_the_setting_the_key_points_at()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Enabled"] = "true",
            ["Auth:Provider"] = "B2C",
            ["Loom:EnvironmentKey"] = "my_environment",
            ["my_environment"] = "dev",
            ["AzureAdB2C:Instance"] = "https://contoso{0}.b2clogin.com/",
            ["AzureAdB2C:Domain"] = "contoso{0}.onmicrosoft.com",
            ["AzureAdB2C:ClientId"] = "x",
            ["AzureAdB2C:ClientSecret"] = "y",
        });

        var act = () => builder.Services.AddLoomSecurity(builder.Configuration);

        act.Should().NotThrow();
    }

    [Fact]
    public void B2c_without_an_instance_stops_the_host_starting()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:Enabled"] = "true", ["Auth:Provider"] = "B2C", ["AzureAdB2C:ClientId"] = "x", ["AzureAdB2C:ClientSecret"] = "y" });

        var act = () => builder.Services.AddLoomSecurity(builder.Configuration);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Instance*");
    }

    private Task StartWithTokensAsync(InMemoryAccessTokenStore store, bool tokensOn = true, string? permission = null) => StartAsync(new Dictionary<string, string?>
    {
        ["Auth:Enabled"] = "true",
        ["Auth:Provider"] = "Oidc",
        ["Auth:PersonalTokens"] = tokensOn ? "true" : "false",
        ["Auth:Permission"] = permission,
        ["Auth:AllowedEmailDomains"] = "example.com",
        ["Oidc:Authority"] = "http://127.0.0.1:9/",
        ["Oidc:ClientId"] = "00000000-0000-0000-0000-000000000001",
        ["Oidc:ClientSecret"] = "not-a-real-secret",
    },
    services =>
    {
        var metadata = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration { Issuer = "http://127.0.0.1:9/", AuthorizationEndpoint = "http://127.0.0.1:9/authorize" });
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o => o.ConfigurationManager = metadata);
        services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, o => o.ConfigurationManager = metadata);
        services.AddSingleton<IAccessTokenStore>(store);
    });

    private async Task<HttpStatusCode> PostMcpAsync(string? bearer)
    {
        const string initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(initialize, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        if (bearer is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        }

        return (await _client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }

    [Fact]
    public async Task A_personal_access_token_opens_mcp_for_its_owner()
    {
        var store = new InMemoryAccessTokenStore();
        var token = await store.CreateAsync("ann@example.com", "t", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);
        await StartWithTokensAsync(store);

        (await PostMcpAsync(token.Value)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_revoked_unknown_or_missing_token_is_refused()
    {
        var store = new InMemoryAccessTokenStore();
        var token = await store.CreateAsync("ann@example.com", "t", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);
        await store.RevokeAsync("ann@example.com", token.Info.Id, TestContext.Current.CancellationToken);
        await StartWithTokensAsync(store);

        (await PostMcpAsync(token.Value)).Should().Be(HttpStatusCode.Unauthorized);
        (await PostMcpAsync(AccessTokenFormat.Generate())).Should().Be(HttpStatusCode.Unauthorized);
        (await PostMcpAsync("some-other-bearer")).Should().Be(HttpStatusCode.Unauthorized);
        (await PostMcpAsync(null)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Tokens_can_be_turned_off()
    {
        var store = new InMemoryAccessTokenStore();
        var token = await store.CreateAsync("ann@example.com", "t", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);
        await StartWithTokensAsync(store, tokensOn: false);

        (await PostMcpAsync(token.Value)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_whose_owner_is_outside_the_allowed_email_domains_is_refused()
    {
        var store = new InMemoryAccessTokenStore();
        var token = await store.CreateAsync("mallory@elsewhere.org", "t", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);
        await StartWithTokensAsync(store);

        (await PostMcpAsync(token.Value)).Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }
}
