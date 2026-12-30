using System.Globalization;
using FluentAssertions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Components;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor.Services;

namespace Loom.Mcp.Tests.Rendering;

public sealed class RepoHistoryComponentTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"history-page-{Guid.NewGuid():N}.db");
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(ct);
        var at = DateTimeOffset.UtcNow.AddDays(-3);
        var api = new RepoFacts { Name = "api" };
        api.History.Add(new HistoryFact("a1", at, "Sam", "VEL-1 add <b>thing</b>", ["VEL-1"]));
        api.History.Add(new HistoryFact("a2", at, "Sam", "tidy", []));
        var ui = new RepoFacts { Name = "ui" };
        ui.History.Add(new HistoryFact("u1", at, "Kit", "VEL-1 ui side", ["VEL-1"]));
        var quiet = new RepoFacts { Name = "quiet" };
        var broken = new RepoFacts { Name = "broken" };
        broken.Meta.Add(new RepoMetaFact(RepoMetaKinds.HistoryNote, "Commit history could not be read: 403", string.Empty));
        await new SqliteCatalogueWriter(factory).SaveAsync(new ScanResult([api, ui, quiet, broken], []), at, at, ct);

        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ICatalogueReader>(new SqliteCatalogueReader(factory))
            .AddMudServices()
            .BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private async Task<string> RenderAsync(string repo)
    {
        await using var renderer = new HtmlRenderer(_services, _services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RepoHistory>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Repo"] = repo }))).ToHtmlString());
    }

    [Fact]
    public async Task Shows_each_ticket_with_its_latest_change_and_the_other_repos()
    {
        var html = await RenderAsync("api");

        html.Should().Contain("History").And.Contain("VEL-1").And.Contain("href=\"repo/ui\"");
        html.Should().Contain("VEL-1 add &lt;b&gt;thing&lt;/b&gt;");
        html.Should().Contain("1 merged commit names no ticket");
        html.Should().Contain("does not mean one repo depends on another");
        html.Should().Contain(DateTimeOffset.UtcNow.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Says_when_there_is_nothing_and_when_it_could_not_be_read()
    {
        (await RenderAsync("quiet")).Should().Contain("No merged commits");
        (await RenderAsync("broken")).Should().Contain("could not be read in full").And.NotContain("No merged commits");
    }
}
