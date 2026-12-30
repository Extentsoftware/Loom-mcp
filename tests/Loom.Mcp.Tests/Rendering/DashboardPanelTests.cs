using FluentAssertions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Components.Dashboard;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Loom.Mcp.Tests.Rendering;

public sealed class DashboardPanelTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"dashboard-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().BuildServiceProvider();
    private SqliteCatalogueReader _reader = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(ct);
        var at = DateTimeOffset.UtcNow.AddDays(-3);
        var api = new RepoFacts { Name = "api", ReadmeText = "# Api" };
        api.History.Add(new HistoryFact("a1", at, "Sam", "VEL-1 add", ["VEL-1", "VEL-2"]));
        api.History.Add(new HistoryFact("a2", at.AddDays(-100), "Sam", "old", []));
        await new SqliteCatalogueWriter(factory).SaveAsync(new ScanResult([api, new RepoFacts { Name = "bare" }], []), at, at, ct);
        _reader = new SqliteCatalogueReader(factory, null, () => ContributorAliases.Parse("Sam = Sam Reid"));
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        await using var renderer = new HtmlRenderer(_services, _services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    [Fact]
    public async Task The_reader_gives_recent_commits_with_aliases_and_repos_without_a_readme()
    {
        var ct = TestContext.Current.CancellationToken;

        var activity = await _reader.GetActivityAsync(DateTimeOffset.UtcNow.AddDays(-30), ct);

        activity.Should().HaveCount(2).And.OnlyContain(c => c.Repo == "api" && c.Sha == "a1" && c.Author == "Sam Reid");
        activity.Select(c => c.Ticket).Should().BeEquivalentTo("VEL-1", "VEL-2");
        (await _reader.GetReposWithoutReadmeAsync(ct)).Should().BeEquivalentTo("bare");
    }

    [Fact]
    public async Task The_briefing_leads_with_the_counts_and_what_to_do()
    {
        var html = await RenderAsync<BriefingPanel>(new()
        {
            ["RepoCount"] = 12, ["Failures"] = 1, ["GapRepos"] = 4, ["BehindPackages"] = 7, ["OneEndedChannels"] = 0,
            ["MostCalled"] = new List<RankedItem> { new("<api>", 6) },
        });

        html.Should().Contain("12 repos scanned. 1 failed, and 4").And.Contain("Fix 1 failed scan").And.Contain("Plan package upgrades");
        html.Should().NotContain("Check one-ended channels");
        html.Should().Contain("href=\"repo/%3Capi%3E\"").And.Contain("&lt;api&gt;").And.NotContain("<api>");
    }

    [Fact]
    public async Task The_estate_has_a_square_for_every_repo_and_every_failure()
    {
        var html = await RenderAsync<EstatePanel>(new()
        {
            ["Repos"] = new List<string> { "b", "a" }, ["WithGaps"] = new HashSet<string> { "a" }, ["Failures"] = 2,
        });

        html.Split("class=\"dash-cell ").Length.Should().Be(5);
        html.Should().Contain("title=\"a: has gaps\"").And.Contain("2 failed to scan").And.Contain("1 with gaps");
    }

    [Fact]
    public async Task Activity_names_each_reason_and_says_when_there_is_no_history()
    {
        var overview = new DashboardOverview(
            3, 1,
            [new Hotspot("api", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 5], 6, 2)],
            [new RiskRepo("core", 9, [new RiskSign("No commits in a year", true)])],
            [new ChartDot("core", 9, 0, 0, 1, 1)]);

        var html = await RenderAsync<ActivityPanel>(new() { ["Overview"] = overview, ["HasHistory"] = true });
        var none = await RenderAsync<ActivityPanel>(new() { ["Overview"] = overview, ["HasHistory"] = false });

        html.Should().Contain("9 repos call it").And.Contain("No commits in a year").And.Contain("heat5").And.Contain("1 commit\"");
        html.Should().Contain("left:2%;bottom:84%");
        none.Should().Contain("No commit history has been read").And.NotContain("dash-weeks");
    }
}
