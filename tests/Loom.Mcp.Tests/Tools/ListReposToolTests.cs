using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using Loom.Mcp.Host.Tools;
using FluentAssertions;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Tests.Tools;

public sealed class ListReposToolTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"catalogue-{Guid.NewGuid():N}.db");
    private SqliteCatalogueReader _reader = null!;

    public async ValueTask InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(TestContext.Current.CancellationToken);
        var goals = new RepoFacts { Name = "goals-api", ReadmeSummary = "Goals API - manages goals" };
        var language = new RepoFacts { Name = "language-api", ReadmeSummary = "Translates text" };
        await new SqliteCatalogueWriter(factory).SaveAsync(new ScanResult([goals, language], []), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        _reader = new SqliteCatalogueReader(factory);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Listing_without_a_filter_returns_names_only()
    {
        var result = await RepoTools.ListReposAsync(_reader, null, null, TestContext.Current.CancellationToken);

        var list = result.Should().BeOfType<RepoNameList>().Subject;
        list.Total.Should().Be(2);
        list.Names.Should().BeEquivalentTo("goals-api", "language-api");
    }

    [Fact]
    public async Task Listing_with_a_text_filter_returns_summaries()
    {
        var result = await RepoTools.ListReposAsync(_reader, "manages goals", null, TestContext.Current.CancellationToken);

        result.Should().BeAssignableTo<IReadOnlyList<RepoSummary>>().Which.Should().ContainSingle(r => r.Name == "goals-api");
    }
}
