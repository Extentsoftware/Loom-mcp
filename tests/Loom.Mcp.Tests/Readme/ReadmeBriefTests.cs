using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Readme;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Loom.Mcp.Tests.Readme;

public sealed class ReadmeBriefTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"catalogue-{Guid.NewGuid():N}.db");
    private SqliteReadmeBriefStore _store = null!;
    private readonly CountingSummariser _summariser = new();

    private sealed class CountingSummariser : IReadmeSummariser
    {
        public int Calls;
        public bool Fail;

        public Task<string?> SummariseAsync(string repo, string readmeText, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Fail ? throw new InvalidOperationException("model down") : Task.FromResult<string?>($"brief of {repo}");
        }
    }

    public async ValueTask InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(TestContext.Current.CancellationToken);
        _store = new SqliteReadmeBriefStore(factory);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    private ReadmeBriefService Service() => new(_summariser, _store, NullLogger<ReadmeBriefService>.Instance);

    private static readonly string Long = new('x', ReadmeBriefService.MinChars + 10);

    [Fact]
    public async Task A_long_readme_gets_a_brief_stored_against_its_hash()
    {
        var written = await Service().RefreshAsync([("goals-api", Long)], TestContext.Current.CancellationToken);

        written.Should().Be(1);
        (await _store.GetAsync("goals-api", ReadmeHash.Of(Long), TestContext.Current.CancellationToken)).Should().Be("brief of goals-api");
    }

    [Fact]
    public async Task An_unchanged_readme_is_not_summarised_again()
    {
        await Service().RefreshAsync([("goals-api", Long)], TestContext.Current.CancellationToken);
        await Service().RefreshAsync([("goals-api", Long)], TestContext.Current.CancellationToken);

        _summariser.Calls.Should().Be(1);
    }

    [Fact]
    public async Task A_changed_readme_gets_a_new_brief_and_the_old_one_no_longer_matches()
    {
        await Service().RefreshAsync([("goals-api", Long)], TestContext.Current.CancellationToken);
        var changed = Long + "more";
        await Service().RefreshAsync([("goals-api", changed)], TestContext.Current.CancellationToken);

        _summariser.Calls.Should().Be(2);
        (await _store.GetAsync("goals-api", ReadmeHash.Of(Long), TestContext.Current.CancellationToken)).Should().BeNull();
        (await _store.GetAsync("goals-api", ReadmeHash.Of(changed), TestContext.Current.CancellationToken)).Should().NotBeNull();
    }

    [Fact]
    public async Task A_short_or_missing_readme_is_not_summarised()
    {
        var written = await Service().RefreshAsync([("a", "short"), ("b", null)], TestContext.Current.CancellationToken);

        written.Should().Be(0);
        _summariser.Calls.Should().Be(0);
    }

    [Fact]
    public async Task A_failing_summary_is_skipped_without_stopping_the_others()
    {
        _summariser.Fail = true;

        var written = await Service().RefreshAsync([("a", Long), ("b", Long)], TestContext.Current.CancellationToken);

        written.Should().Be(0);
    }

    [Fact]
    public async Task Progress_is_reported_for_every_long_readme_ending_at_the_total()
    {
        var reports = new System.Collections.Concurrent.ConcurrentBag<(int Done, int Total)>();

        await Service().RefreshAsync([("a", Long), ("b", Long), ("c", Long), ("d", "short")], TestContext.Current.CancellationToken, (d, t) => reports.Add((d, t)));

        reports.Should().Contain((0, 3)).And.Contain((3, 3));
        reports.Select(r => r.Total).Distinct().Should().Equal(3);
    }

    [Fact]
    public void A_later_stage_restarts_the_bar_and_names_what_it_counts()
    {
        var monitor = new Loom.Mcp.Host.Scanning.ScanMonitor();
        monitor.Begin("manual");
        monitor.Report(new Loom.Mcp.Core.Scanning.ScanProgress("Scanning", 111, 111, 0));

        monitor.Step("Summarising READMEs", "READMEs", 62, 5);

        var now = monitor.Current;
        (now.Phase, now.Unit, now.Total, now.Done).Should().Be(("Summarising READMEs", "READMEs", 62, 5));
    }

    [Fact]
    public void Selector_returns_short_readmes_whole_and_long_ones_as_the_brief()
    {
        ReadmeSelector.Choose("tiny", "unused", false).Kind.Should().Be("full");
        var chosen = ReadmeSelector.Choose(Long, "the brief", false);
        chosen.Kind.Should().Be("brief");
        chosen.Text.Should().Be("the brief");
        chosen.FullLength.Should().Be(Long.Length);
    }

    [Fact]
    public void Selector_returns_everything_when_asked_and_a_capped_start_when_there_is_no_brief()
    {
        ReadmeSelector.Choose(Long, "the brief", true).Text.Should().Be(Long);
        var big = new string('y', 9_000);
        var fallback = ReadmeSelector.Choose(big, null, false);
        fallback.Kind.Should().Be("truncated");
        fallback.Text.Should().HaveLength(ReadmeSelector.FallbackChars);
    }
}
