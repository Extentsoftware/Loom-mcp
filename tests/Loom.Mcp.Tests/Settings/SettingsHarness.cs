using System.Security.Claims;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Security;
using Loom.Mcp.Host.Settings;
using Loom.Mcp.Tests.Support;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Loom.Mcp.Tests.Settings;

/// <summary>A real settings database and key ring in a temp folder, layered over in-memory defaults the way the host layers them over appsettings.</summary>
public sealed class SettingsHarness : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "loom-settings-" + Guid.NewGuid().ToString("N"));

    public SettingsHarness(Dictionary<string, string?>? defaults = null, bool authEnabled = false, string adminEmail = "", IEnumerable<SettingDefinition>? extra = null)
    {
        Directory.CreateDirectory(_folder);
        Database = new SettingsDatabase(Path.Combine(_folder, "catalogue.db"));
        Protector = SettingsProtector.Create(Database.KeyFolder);
        Source = new SettingsConfigurationSource(Database, Protector);
        Configuration = new ConfigurationBuilder().AddInMemoryCollection(defaults ?? []).Add(Source).Build();
        Auth = new AuthOptions { Enabled = authEnabled };
        Setup = new StaticOptionsMonitor<SetupOptions>(new SetupOptions { AdminEmail = adminEmail });
        Token = new SetupToken(Auth, Setup);
        Lifetime = new FakeLifetime();
        Service = new SettingsService(Configuration, Database, Protector, Source, new SettingDefinitions(extra ?? []), new FakeSource(), Lifetime);
    }

    public SettingsDatabase Database { get; }

    public SettingsProtector Protector { get; }

    public SettingsConfigurationSource Source { get; }

    public IConfigurationRoot Configuration { get; }

    public AuthOptions Auth { get; }

    public StaticOptionsMonitor<SetupOptions> Setup { get; }

    public SetupToken Token { get; }

    public FakeLifetime Lifetime { get; }

    public SettingsService Service { get; }

    public SettingsAccess AccessFor(ClaimsPrincipal? user = null) =>
        new(new FakeAuthentication(user ?? new ClaimsPrincipal(new ClaimsIdentity())), Auth, Setup, Token);

    public static ClaimsPrincipal SignedIn(string email, params Claim[] extra) =>
        new(new ClaimsIdentity([new Claim("email", email), .. extra], "test"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // SQLite may still hold the file; the temp folder is cleaned by the OS later.
        }
    }

    private sealed class FakeAuthentication(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakeSource : IRepoSource
    {
        public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RepoHandle>>([new RepoHandle("a", null, null, _ => throw new NotSupportedException()), new RepoHandle("b", null, null, _ => throw new NotSupportedException())]);
    }

    public sealed class FakeLifetime : IHostApplicationLifetime
    {
        public bool StopRequested { get; private set; }

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => StopRequested = true;
    }
}
