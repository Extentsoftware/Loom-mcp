using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Tools;
using FluentAssertions;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Tests.Persistence;

public sealed class SecretStoreTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"catalogue-{Guid.NewGuid():N}.db");
    private SqliteCatalogueReader _reader = null!;

    public async ValueTask InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(TestContext.Current.CancellationToken);
        var contacts = new RepoFacts { Name = "contacts-api" };
        contacts.SecretRefs.Add(new SecretRefFact("nalanda-client-id", "code", "certain", "acme-dev-kv", "Api/A.cs"));
        contacts.SecretRefs.Add(new SecretRefFact("nalanda-client-id", "setting", "probable", "acme-dev-kv", "Api/appsettings.json"));
        contacts.SecretRefs.Add(new SecretRefFact("acme-{env}-cache", "code", "pattern", null, "Api/B.cs"));
        var sales = new RepoFacts { Name = "sales-api" };
        sales.SecretRefs.Add(new SecretRefFact("nalanda-client-id", "code", "certain", null, "S.cs"));
        await new SqliteCatalogueWriter(factory).SaveAsync(new ScanResult([contacts, sales], []), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        _reader = new SqliteCatalogueReader(factory);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task One_row_per_repo_and_secret_with_the_strongest_confidence_and_all_kinds()
    {
        var hits = await SecretTools.FindSecretUsageAsync(_reader, "nalanda", null, 100, TestContext.Current.CancellationToken);

        hits.Should().HaveCount(2);
        var contacts = hits.Single(h => h.Repo == "contacts-api");
        contacts.Confidence.Should().Be("certain");
        contacts.Kinds.Split(',').Should().BeEquivalentTo("code", "setting");
        contacts.FileCount.Should().Be(2);
        contacts.Vault.Should().Be("acme-dev-kv");
    }

    [Fact]
    public async Task A_repo_filter_lists_everything_it_uses_and_a_pattern_is_kept()
    {
        var hits = await SecretTools.FindSecretUsageAsync(_reader, null, "contacts-api", 100, TestContext.Current.CancellationToken);

        hits.Select(h => h.Name).Should().BeEquivalentTo("nalanda-client-id", "acme-{env}-cache");
        hits.Single(h => h.Name.Contains('{', StringComparison.Ordinal)).Confidence.Should().Be("pattern");
    }

    [Fact]
    public async Task A_rescan_replaces_the_stored_secrets()
    {
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await new SqliteCatalogueWriter(factory).SaveAsync(new ScanResult([new RepoFacts { Name = "contacts-api" }], []), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        (await _reader.FindSecretUsageAsync(null, null, 100, TestContext.Current.CancellationToken)).Should().BeEmpty();
    }
}
