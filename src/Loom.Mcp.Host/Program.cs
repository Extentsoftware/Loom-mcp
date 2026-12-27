using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MudBlazor.Services;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Host.Chat;
using Loom.Mcp.Host.Components;
using Loom.Mcp.Host.Discovery;
using Loom.Mcp.Host.Groups;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Scanning;
using Loom.Mcp.Host.Security;
using Loom.Mcp.Host.Settings;
using Loom.Mcp.Host.Sources;
using Loom.Mcp.Host.Tools;

var builder = WebApplication.CreateBuilder(args);

// A profile is a settings file for one organisation (profiles/<name>.json). It sits above appsettings and below environment variables.
if (builder.Configuration["Loom:Profile"] is { Length: > 0 } profile)
{
    builder.Configuration.AddProfile(profile);
}

// B2C sign-in cookies are chunked and can pass Kestrel's default 32 KB header budget, which breaks the Blazor negotiate call.
builder.WebHost.ConfigureKestrel(o =>
{
    o.Limits.MaxRequestHeadersTotalSize = 65536;
    o.Limits.MaxRequestHeaderCount = 200;
});

// Settings saved on the settings page sit above appsettings and below environment variables, so they must be loaded before anything reads auth or source options.
var settingsDatabase = new SettingsDatabase(builder.Configuration[$"{CatalogueOptions.SectionName}:{nameof(CatalogueOptions.DatabasePath)}"] ?? new CatalogueOptions().DatabasePath);
var settingsProtector = SettingsProtector.Create(settingsDatabase.KeyFolder);
var settingsSource = new SettingsConfigurationSource(settingsDatabase, settingsProtector);
((IConfigurationBuilder)builder.Configuration).Add(settingsSource);
builder.Services.AddSingleton(settingsDatabase);
builder.Services.AddSingleton(settingsProtector);
builder.Services.AddSingleton(settingsSource);
builder.Services.AddDataProtection().SetApplicationName(SettingsProtector.ApplicationName).PersistKeysToFileSystem(new DirectoryInfo(settingsDatabase.KeyFolder));

var authEnabled = builder.Configuration.IsAuthEnabled();
builder.Services.AddLoomSecurity(builder.Configuration);
builder.Services.Configure<SetupOptions>(builder.Configuration.GetSection(SetupOptions.SectionName));
builder.Services.AddSingleton<SetupToken>();
builder.Services.AddHostedService<SetupTokenAnnouncer>();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<SourceProfileService>();
builder.Services.AddSingleton<RepoBrowser>();
builder.Services.AddScoped<SettingsAccess>();

builder.Services.Configure<CatalogueOptions>(builder.Configuration.GetSection(CatalogueOptions.SectionName));
builder.Services.PostConfigure<CatalogueOptions>(o =>
{
    o.AzureDevOps.Pat ??= Environment.GetEnvironmentVariable("AZURE_DEVOPS_PAT");
    o.AzureDevOps.Token ??= Environment.GetEnvironmentVariable("AZURE_DEVOPS_TOKEN");
    o.GitHub.Token ??= Environment.GetEnvironmentVariable("GITHUB_TOKEN");
});

// Handlers that hold IOptions<CatalogueOptions> see a saved setting at once, not only after a restart.
builder.Services.AddSingleton<IOptions<CatalogueOptions>, LiveOptions<CatalogueOptions>>();

builder.Services.AddSingleton<SqliteConnectionFactory>();
builder.Services.AddSingleton<ISavedAnswerStore, SqliteSavedAnswerStore>();
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAccessTokenStore, SqliteAccessTokenStore>();
builder.Services.AddSingleton<Loom.Mcp.Host.Readme.IReadmeSummariser, Loom.Mcp.Host.Readme.ChatReadmeSummariser>();

builder.Services.AddSingleton<Loom.Mcp.Host.Overview.IRepoPurposeWriter, Loom.Mcp.Host.Overview.ChatRepoPurposeWriter>();
builder.Services.AddSingleton<IFactExtractor, ReadmeExtractor>();
builder.Services.AddSingleton<IFactExtractor, HostingExtractor>();
builder.Services.AddSingleton<IFactExtractor, DeploymentUnitExtractor>();
builder.Services.AddSingleton<IFactExtractor, PlatformIoExtractor>();
builder.Services.AddSingleton<IFactExtractor, NuGetPackageExtractor>();
builder.Services.AddSingleton<IFactExtractor, NpmPackageExtractor>();
builder.Services.AddSingleton<IFactExtractor, PythonPackageExtractor>();
builder.Services.AddSingleton<IFactExtractor, AppSettingsExtractor>();
builder.Services.AddSingleton<IFactExtractor, HttpClientCallExtractor>();
builder.Services.AddSingleton<IFactExtractor, FrontendConfigExtractor>();
builder.Services.AddSingleton<IFactExtractor, ApiEndpointExtractor>();
builder.Services.AddSingleton<IFactExtractor, DbAccessExtractor>();
builder.Services.AddSingleton<IFactExtractor, DataStoreExtractor>();
builder.Services.AddSingleton<IFactExtractor, KeyVaultSecretExtractor>();
builder.Services.AddSingleton<IFactExtractor, ServiceBusExtractor>();
builder.Services.AddSingleton<IFactExtractor, OwnershipExtractor>();
builder.Services.AddSingleton<IFactExtractor, TestFileExtractor>();
builder.Services.AddSingleton<IFactExtractor, ProjectLayoutExtractor>();
builder.Services.AddSingleton<IFactExtractor, RunFactsExtractor>();
builder.Services.AddSingleton<IFactExtractor, ContainerLinkExtractor>();
builder.Services.AddSingleton<DiscoveryPlugins>();
builder.Services.AddSingleton(sp => new SettingDefinitions(sp.GetRequiredService<DiscoveryPlugins>().Definitions()));

builder.Services.AddSingleton<IAzureDevOpsTokenProvider, DefaultAzureCredentialTokenProvider>();
builder.Services.AddHttpClient(PipelineReaders.HttpClientName);

builder.Services.AddHttpClient(AzureDevOpsRepoSourceFactory.HttpClientName);
builder.Services.AddHttpClient(GitHubRepoSourceFactory.HttpClientName, c => c.Timeout = TimeSpan.FromMinutes(15));
builder.Services.AddSingleton<IRepoSourceFactory, LocalFolderRepoSourceFactory>();
builder.Services.AddSingleton<IRepoSourceFactory, AzureDevOpsRepoSourceFactory>();
builder.Services.AddSingleton<IRepoSourceFactory, GitHubRepoSourceFactory>();

// Each group has its own catalogue, scan and sources. These resolve to the group being looked at.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<CatalogueGroups>();
builder.Services.AddScoped<GroupSelection>();
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Reader);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Source);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Naming);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Scans);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.ReadmeBriefs);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Overviews);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Pipelines);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Stamp);
builder.Services.AddScoped(sp => sp.GetRequiredService<GroupSelection>().Current.Preview);
builder.Services.AddScoped<Loom.Mcp.Host.Insights.PipelineInsights>();
builder.Services.AddHostedService<ScanBackgroundService>();

builder.Services.Configure<CatalogueChatOptions>(builder.Configuration.GetSection(CatalogueChatOptions.SectionName));
builder.Services.AddSingleton<IOptions<CatalogueChatOptions>, LiveOptions<CatalogueChatOptions>>();
builder.Services.AddSingleton<OpenAiChatClientProvider>();
builder.Services.AddSingleton<AnthropicChatClientProvider>();
builder.Services.AddSingleton<IChatClientProvider, ConfiguredChatClientProvider>();
builder.Services.AddScoped<IMcpToolSource, McpToolSource>();
builder.Services.AddScoped<ICatalogueAgentFactory, CatalogueAgentFactory>();
builder.Services.AddScoped<CatalogueChatSession>();
builder.Services.AddScoped<ChatConversation>();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();

builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "Loom MCP", Version = "1.0.0" })
    .WithHttpTransport(o => o.ConfigureSessionOptions = UntrustedContent.DescribeAsync)
    .WithToolsFromAssembly()
    .WithRequestFilters(f =>
    {
        f.AddCallToolFilter(UnknownArgumentGuard.Wrap);
        f.AddCallToolFilter(AmbiguousRepoGuard.Wrap);
    });

var app = builder.Build();

var groups = app.Services.GetRequiredService<CatalogueGroups>();
await groups.InitialiseAsync(app.Lifetime.ApplicationStopping);

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseLoomSecurityHeaders();
app.UseStaticFiles();
app.UseLoomSecurity(authEnabled);
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
// /mcp serves whichever group is the default and /mcp/{group} each one by name, so an unknown name is simply not found.
foreach (var path in groups.All.Where(g => g.Id != CatalogueGroups.DefaultId).Select(g => $"/mcp/{g.Id}").Prepend("/mcp"))
{
    var mcp = app.MapMcp(path);
    if (authEnabled)
    {
        mcp.RequireAuthorization(SecurityExtensions.McpPolicy);
    }
}

if (authEnabled)
{
    app.MapLoomSecurityEndpoints();
}

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();

public partial class Program;
