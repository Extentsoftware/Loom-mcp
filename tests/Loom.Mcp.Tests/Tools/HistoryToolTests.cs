using FluentAssertions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Tools;
using Microsoft.Data.Sqlite;
using ModelContextProtocol;

namespace Loom.Mcp.Tests.Tools;

public sealed class HistoryToolTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"history-{Guid.NewGuid():N}.db");
    private SqliteCatalogueReader _reader = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(ct);
        var at = DateTimeOffset.UtcNow.AddDays(-10);
        var api = new RepoFacts { Name = "api" };
        api.History.Add(new HistoryFact("a1", at, "Sam", "VEL-1 api side", ["VEL-1"]));
        var ui = new RepoFacts { Name = "ui" };
        ui.History.Add(new HistoryFact("u1", at.AddDays(1), "Kit", "VEL-1 ui side", ["VEL-1"]));
        ui.Meta.Add(new RepoMetaFact(RepoMetaKinds.HistoryNote, "Commit history could not be read: 403", string.Empty));
        await new SqliteCatalogueWriter(factory).SaveAsync(new ScanResult([api, ui], []), at, at, ct);
        _reader = new SqliteCatalogueReader(factory);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_repo_gives_its_tickets_and_says_what_a_shared_ticket_does_not_prove()
    {
        var report = await HistoryTools.GetHistoryAsync(_reader, repo: "API", cancellationToken: TestContext.Current.CancellationToken);

        report.Tickets.Should().ContainSingle().Which.OtherRepos.Should().Equal("ui");
        report.Notes.Should().Contain(n => n.Contains("does not mean", StringComparison.Ordinal));
        report.Notes.Should().NotContain(n => n.Contains("could not be read in full", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_ticket_is_found_in_any_case_and_warns_of_incomplete_histories()
    {
        var report = await HistoryTools.GetHistoryAsync(_reader, ticket: " vel-1 ", cancellationToken: TestContext.Current.CancellationToken);

        report.Ticket.Should().Be("VEL-1");
        report.Repos.Select(r => r.Repo).Should().Equal("api", "ui");
        report.Notes.Should().Contain(n => n.Contains("1 repo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unknown_ticket_says_nothing_merged_names_it()
    {
        var report = await HistoryTools.GetHistoryAsync(_reader, ticket: "VEL-9", cancellationToken: TestContext.Current.CancellationToken);

        report.Repos.Should().BeEmpty();
        report.Notes.Should().Contain(n => n.StartsWith("No merged commit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_ticket_missing_from_one_repo_is_not_said_to_be_missing_everywhere()
    {
        var report = await HistoryTools.GetHistoryAsync(_reader, "api", "VEL-1", since: "2999-01-01", cancellationToken: TestContext.Current.CancellationToken);

        report.Notes.Should().Contain("No merged commit that was read in api since 2999-01-01 names VEL-1.");
    }

    [Fact]
    public async Task A_date_limits_the_other_repos_too()
    {
        var since = DateTimeOffset.UtcNow.AddDays(-9.5).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        var earlier = await HistoryTools.GetHistoryAsync(_reader, "ui", since: since, cancellationToken: TestContext.Current.CancellationToken);

        earlier.Tickets.Should().ContainSingle().Which.OtherRepos.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("nope", null, null)]
    [InlineData("api", null, "soon")]
    public async Task Bad_arguments_are_refused(string? repo, string? ticket, string? since)
    {
        var call = () => HistoryTools.GetHistoryAsync(_reader, repo, ticket, since, cancellationToken: TestContext.Current.CancellationToken);

        await call.Should().ThrowAsync<McpException>();
    }
}
