using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Tests.Persistence;

public sealed class SqliteCatalogueTests : IAsyncLifetime
{
    private static readonly string[] ContainerHosting = ["container-image"];
    private static readonly string[] SearchKinds =["repo", "endpoint", "database", "servicebus"];

    private readonly string _path =Path.Combine(Path.GetTempPath(), $"catalogue-{Guid.NewGuid():N}.db");
    private SqliteCatalogueWriter _writer = null!;
    private SqliteCatalogueReader _reader = null!;

    public async ValueTask InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await factory.InitialiseAsync(TestContext.Current.CancellationToken);
        _writer = new SqliteCatalogueWriter(factory);
        _reader = new SqliteCatalogueReader(factory);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    private static ScanResult TwoRepos()
    {
        var goals = new RepoFacts { Name = "goals-api", Url = "https://dev.azure.com/o/p/_git/goals-api", Branch = "master", ReadmeSummary = "Goals API - manages goals", ReadmeText = "# Goals API\n\nFull text with deployment notes." };
        goals.Hosting.Add(new HostingFact("container-image", "Dockerfile"));
        goals.Endpoints.Add(new EndpointFact("external", "GET", "/api/goals/{id}", "Goals.Api/GoalsController.cs"));
        goals.DbAccess.Add(new DbAccessFact("table", "compliance.Goals", "write", "Repo/G.cs"));
        goals.BusLinks.Add(new BusLinkFact("publishes", "goals.created", null, "GoalCreatedEvent", "Bus.cs"));
        goals.ServiceLinks.Add(new ServiceLinkFact("LanguageApiConfiguration:BaseUrl", "http://localhost:8086", "language-api", "appsettings.json"));

        var language = new RepoFacts { Name = "language-api" };
        language.DbAccess.Add(new DbAccessFact("table", "compliance.Goals", "read", "Repo/L.cs"));
        language.BusLinks.Add(new BusLinkFact("consumes", "goals.created", "language-sub", null, "appsettings.json"));
        return new ScanResult([goals, language], [new ScanFailure("broken-repo", "boom")]);
    }

    private Task SaveAsync(ScanResult result) =>
        _writer.SaveAsync(result, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Lists_repos_with_counts_and_filters_by_text_and_hosting()
    {
        await SaveAsync(TwoRepos());
        var ct = TestContext.Current.CancellationToken;

        var all = await _reader.ListReposAsync(null, null, ct);
        var hosted = await _reader.ListReposAsync(null, "container-image", ct);
        var byText = await _reader.ListReposAsync("manages goals", null, ct);

        all.Select(r => r.Name).Should().Equal("goals-api", "language-api");
        all[0].Should().BeEquivalentTo(new { Endpoints = 1, DatabaseObjects = 1, BusLinks = 1, Hosting = ContainerHosting });
        hosted.Should().ContainSingle().Which.Name.Should().Be("goals-api");
        byText.Should().ContainSingle().Which.Name.Should().Be("goals-api");
    }

    [Fact]
    public async Task Keeps_history_by_ticket_and_replaces_it_on_the_next_scan()
    {
        var ct = TestContext.Current.CancellationToken;
        var at = new DateTimeOffset(2026, 5, 1, 10, 30, 0, TimeSpan.FromHours(1));
        var scan = TwoRepos();
        scan.Repos[0].History.Add(new HistoryFact("a1", at, "Sam", "VEL-1 and ATS-2", ["VEL-1", "ATS-2"]));
        scan.Repos[0].History.Add(new HistoryFact("a2", at.AddDays(1), "Sam", "tidy", []));
        scan.Repos[1].History.Add(new HistoryFact("b1", at, "Kit", "VEL-1 other side", ["VEL-1"]));
        await SaveAsync(scan);

        var goals = await _reader.GetHistoryAsync("GOALS-API", null, null, ct);
        var ticket = await _reader.GetHistoryAsync(null, "VEL-1", null, ct);
        var recent = await _reader.GetHistoryAsync("goals-api", null, at.AddHours(1), ct);
        var others = await _reader.GetTicketReposAsync("goals-api", null, ct);

        goals.Select(e => (e.Sha, e.Ticket)).Should().Equal(("a2", null), ("a1", "ATS-2"), ("a1", "VEL-1"));
        goals[2].At.Should().Be(at);
        ticket.Select(e => e.Repo).Should().BeEquivalentTo("goals-api", "language-api");
        recent.Should().ContainSingle().Which.Sha.Should().Be("a2");
        others["VEL-1"].Should().Equal("goals-api", "language-api");
        others["ATS-2"].Should().Equal("goals-api");

        await SaveAsync(TwoRepos());
        (await _reader.GetHistoryAsync("goals-api", null, null, ct)).Should().BeEmpty();
        (await _reader.GetTicketReposAsync("goals-api", null, ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task Keeps_contributors_in_rank_order_and_the_history_note_apart_from_the_rest()
    {
        var scan = TwoRepos();
        var last = new DateTimeOffset(2026, 5, 1, 9, 30, 0, TimeSpan.Zero);
        scan.Repos[0].Contributors.Add(new ContributorFact("Zed", 9, 4, last));
        scan.Repos[0].Contributors.Add(new ContributorFact("Amy", 2, 0, last));
        scan.Repos[1].Meta.Add(new RepoMetaFact(RepoMetaKinds.HistoryNote, "Commit history could not be read: refused", string.Empty));
        await SaveAsync(scan);
        var ct = TestContext.Current.CancellationToken;

        var goals = await _reader.GetRepoAsync("goals-api", ct);
        var language = await _reader.GetRepoAsync("language-api", ct);
        var estate = await _reader.GetEstateAsync(ct);

        goals!.Contributors.Should().Equal(new ContributorFact("Zed", 9, 4, last), new ContributorFact("Amy", 2, 0, last));
        goals.ContributorNote.Should().BeNull();
        language!.Contributors.Should().BeEmpty();
        language.ContributorNote.Should().Be("Commit history could not be read: refused");
        language.Meta.Should().BeEmpty();
        PeopleAndTests.ContributorsOf(estate, "goals-api").Should().Be("Zed, Amy");
        PeopleAndTests.ContributorsOf(estate, "language-api").Should().BeNull();
    }

    [Fact]
    public async Task Gets_full_repo_detail_and_null_for_an_unknown_repo()
    {
        await SaveAsync(TwoRepos());
        var ct = TestContext.Current.CancellationToken;

        var detail = await _reader.GetRepoAsync("GOALS-API", ct);

        detail.Should().NotBeNull();
        detail!.Endpoints.Should().ContainSingle().Which.Route.Should().Be("/api/goals/{id}");
        detail.ServiceLinks.Should().ContainSingle().Which.TargetRepo.Should().Be("language-api");
        (await _reader.GetRepoAsync("nope", ct)).Should().BeNull();
    }

    [Fact]
    public async Task Dependencies_show_callers_bus_channels_and_shared_tables()
    {
        await SaveAsync(TwoRepos());
        var ct = TestContext.Current.CancellationToken;

        var language = await _reader.GetDependenciesAsync("language-api", ct);

        language!.CalledBy.Should().ContainSingle().Which.Repo.Should().Be("goals-api");
        language.BusChannels.Should().ContainSingle().Which.Publishers.Should().ContainSingle(p => p.Repo == "goals-api");
        language.SharedDatabaseObjects.Should().ContainSingle(s => s.ObjectName == "compliance.Goals" && s.Repo == "goals-api" && s.Operation == "write");
    }

    [Fact]
    public async Task Finds_endpoints_database_usage_bus_map_and_free_text()
    {
        await SaveAsync(TwoRepos());
        var ct = TestContext.Current.CancellationToken;

        (await _reader.FindEndpointsAsync("goals", "external", null, 10, ct)).Should().ContainSingle();
        (await _reader.FindEndpointsAsync("goals", "internal", null, 10, ct)).Should().BeEmpty();
        (await _reader.FindDbUsageAsync("compliance.goals", null, 10, ct)).Select(h => h.Repo).Should().Equal("goals-api", "language-api");
        (await _reader.GetBusMapAsync("language-sub", ct)).Should().ContainSingle();
        (await _reader.GetBusMapAsync("nothing-like-this", ct)).Should().BeEmpty();
        (await _reader.SearchAsync("goals", 50, ct)).Select(h => h.Kind).Should().Contain(SearchKinds);
    }

    [Fact]
    public async Task Db_usage_collapses_files_and_case_variants_into_one_row_per_object_and_operation()
    {
        var repo = new RepoFacts { Name = "adminappapi" };
        repo.DbAccess.Add(new DbAccessFact("table", "account.Organisations", "read", "A.cs"));
        repo.DbAccess.Add(new DbAccessFact("table", "account.organisations", "read", "B.cs"));
        repo.DbAccess.Add(new DbAccessFact("table", "account.Organisations", "read", "C.cs"));
        repo.DbAccess.Add(new DbAccessFact("table", "account.Organisations", "write", "A.cs"));
        await SaveAsync(new ScanResult([repo], []));
        var ct = TestContext.Current.CancellationToken;

        var hits = await _reader.FindDbUsageAsync("organisations", null, 50, ct);
        var detail = await _reader.GetRepoAsync("adminappapi", ct);

        hits.Select(h => $"{h.Operation}:{h.FileCount}").Should().BeEquivalentTo("read:3", "write:1");
        detail!.DbAccess.Should().HaveCount(2);
    }

    [Fact]
    public async Task Every_query_returns_empty_rather_than_throwing_on_an_empty_catalogue()
    {
        var ct = TestContext.Current.CancellationToken;

        (await _reader.ListReposAsync(null, null, ct)).Should().BeEmpty();
        (await _reader.GetRepoAsync("x", ct)).Should().BeNull();
        (await _reader.FindEndpointsAsync(null, null, null, 10, ct)).Should().BeEmpty();
        (await _reader.FindDbUsageAsync("x", null, 10, ct)).Should().BeEmpty();
        (await _reader.GetBusMapAsync(null, ct)).Should().BeEmpty();
        (await _reader.GetDependenciesAsync("x", ct)).Should().BeNull();
        (await _reader.SearchAsync("x", 10, ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task Searches_and_db_lookups_with_no_match_return_empty_on_a_populated_catalogue()
    {
        await SaveAsync(TwoRepos());
        var ct = TestContext.Current.CancellationToken;

        (await _reader.SearchAsync("zzz-no-such-thing", 10, ct)).Should().BeEmpty();
        (await _reader.FindDbUsageAsync("zzz-no-such-thing", null, 10, ct)).Should().BeEmpty();
        (await _reader.ListReposAsync("zzz-no-such-thing", null, ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_repo_with_no_hosting_still_lists()
    {
        await SaveAsync(new ScanResult([new RepoFacts { Name = "bare-repo" }], []));

        var repos = await _reader.ListReposAsync(null, null, TestContext.Current.CancellationToken);

        repos.Should().ContainSingle().Which.Hosting.Should().BeEmpty();
    }

    [Fact]
    public async Task Treats_percent_and_underscore_in_search_text_literally()
    {
        await SaveAsync(TwoRepos());

        (await _reader.FindDbUsageAsync("%", null, 10, TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_scan_replaces_the_old_one_and_status_reports_failures()
    {
        var ct = TestContext.Current.CancellationToken;
        await SaveAsync(TwoRepos());
        await SaveAsync(new ScanResult([new RepoFacts { Name = "only-repo" }], []));

        (await _reader.ListReposAsync(null, null, ct)).Should().ContainSingle().Which.Name.Should().Be("only-repo");
        var status = await _reader.GetScanStatusAsync(ct);
        status.RepoCount.Should().Be(1);
        status.FailureCount.Should().Be(0);
    }

    [Fact]
    public async Task Status_is_empty_before_the_first_scan()
    {
        var status = await _reader.GetScanStatusAsync(TestContext.Current.CancellationToken);

        status.StartedAt.Should().BeNull();
    }

    [Fact]
    public async Task A_packages_ecosystem_is_stored_with_it()
    {
        var ct = CancellationToken.None;
        var web = new RepoFacts { Name = "web" };
        web.Packages.Add(new PackageFact("uses", "react", "^18.2.0", "package.json", Ecosystems.Npm));

        await _writer.SaveAsync(new ScanResult([web], []), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, ct);

        (await _reader.GetPackagesAsync(ct)).Should().ContainSingle().Which.Ecosystem.Should().Be("npm");
    }

    [Fact]
    public async Task Packages_link_the_repo_that_builds_one_to_the_repo_that_uses_it()
    {
        var shared = new RepoFacts { Name = "shared" };
        shared.Packages.Add(new PackageFact("publishes", "Acme.Core", null, "Core/Core.csproj"));
        var api = new RepoFacts { Name = "api" };
        api.Packages.Add(new PackageFact("uses", "Acme.Core", null, "Api/Api.csproj"));
        await SaveAsync(new ScanResult([api, shared], []));
        var ct = TestContext.Current.CancellationToken;

        var dependencies = await _reader.GetDependenciesAsync("shared", ct);
        var estate = await _reader.GetEstateAsync(ct);

        dependencies!.Packages.Should().ContainSingle().Which.Consumer.Should().Be("api");
        estate.Packages.Should().HaveCount(2);
    }

    [Fact]
    public async Task Client_calls_and_endpoint_lines_are_stored_and_read_back()
    {
        var api = new RepoFacts { Name = "api" };
        api.Endpoints.Add(new EndpointFact("external", "GET", "/goals", "Api/GoalsController.cs", 12));
        var web = new RepoFacts { Name = "web" };
        var call = new ClientCallFact("GoalsClient", "GET", "goals", "GoalsApi", "Web/GoalsClient.cs", 3, null, "api", "/goals", "Api/GoalsController.cs:12");
        web.ClientCalls.Add(call);
        await SaveAsync(new ScanResult([api, web], []));
        var ct = TestContext.Current.CancellationToken;

        (await _reader.GetRepoAsync("api", ct))!.Endpoints.Should().ContainSingle().Which.Line.Should().Be(12);
        (await _reader.GetEstateAsync(ct)).ClientCalls.Should().ContainSingle().Which.Call.Should().Be(call);
    }

    [Fact]
    public async Task How_each_link_was_matched_survives_storage()
    {
        var web = new RepoFacts { Name = "web" };
        var placed = new ServiceLinkFact("Goals:BaseUrl", "http://goals", "api", "appsettings.json", 4, LinkResolution.SectionName);
        var unplaced = new ServiceLinkFact("Shop:BaseUrl", "http://localhost", null, "appsettings.json", 7, Candidates: "shop-api, shop-web");
        web.ServiceLinks.AddRange([placed, unplaced]);
        web.DbAccess.Add(new DbAccessFact("table", "dbo.Goals", "read", "appsettings.json"));
        web.DbAccess.Add(new DbAccessFact("table", "dbo.Goals", "read", "Data/Goals.cs"));
        await SaveAsync(new ScanResult([new RepoFacts { Name = "api" }, web], []));
        var ct = TestContext.Current.CancellationToken;

        var estate = await _reader.GetEstateAsync(ct);

        (await _reader.GetRepoAsync("web", ct))!.ServiceLinks.Should().Equal(placed, unplaced);
        estate.Links.Should().Contain(new EstateLink("web", "api", "Goals:BaseUrl", "appsettings.json", 4, LinkResolution.SectionName));
        estate.DbUses.Select(d => d.SourceFile).Should().Equal(["Data/Goals.cs", "appsettings.json"], "code is better proof than configuration, so it comes first");
        (await _reader.GetDependenciesAsync("api", ct))!.CalledBy.Should().ContainSingle().Which.Line.Should().Be(4);
    }

    [Fact]
    public async Task Message_fields_survive_storage()
    {
        var repo = new RepoFacts { Name = "shop" };
        var field = new MessageFieldFact("Acme.OrderPlaced", "Total", "int", true, "Order.cs", 3);
        repo.MessageFields.Add(field);
        await SaveAsync(new ScanResult([repo], []));

        (await _reader.GetEstateAsync(TestContext.Current.CancellationToken)).MessageFields.Should().Equal(new EstateMessageField("shop", field));
    }

    [Fact]
    public async Task A_repo_can_be_viewed_for_one_deployment_only()
    {
        var repo = new RepoFacts { Name = "shop-search" };
        repo.Units.Add(new DeploymentUnitFact("shop-api", "kubernetes", "service", "Api", "Api/Dockerfile", ["Api", "Shared"]));
        repo.Units.Add(new DeploymentUnitFact("shop-console", "azure-container-instance", "job", "Console", "p.yml", ["Console", "Shared"]));
        repo.Endpoints.Add(new EndpointFact("external", "GET", "/search", "Api/SearchController.cs"));
        repo.DbAccess.Add(new DbAccessFact("index", "shop-index", "use", "Shared/Index.cs"));
        repo.DbAccess.Add(new DbAccessFact("cosmos-container", "docs", "use", "Console/Seed.cs"));
        repo.BusLinks.Add(new BusLinkFact("publishes", "shop.topic", null, null, "Console/Publish.cs"));
        await SaveAsync(new ScanResult([repo], []));
        var ct = TestContext.Current.CancellationToken;

        var all = await _reader.GetRepoAsync("shop-search", ct);
        var api = await _reader.GetRepoAsync("shop-search", "SHOP-API", ct);
        var console = await _reader.GetRepoAsync("shop-search", "shop-console", ct);

        all!.Units.Should().HaveCount(2);
        api!.Units.Should().ContainSingle().Which.Unit.Name.Should().Be("shop-api");
        api.Endpoints.Should().ContainSingle();
        api.DbAccess.Select(d => d.ObjectName).Should().Equal("shop-index");
        api.BusLinks.Should().BeEmpty();
        console!.Endpoints.Should().BeEmpty();
        console.DbAccess.Select(d => d.ObjectName).Should().BeEquivalentTo("docs", "shop-index");
        console.BusLinks.Should().ContainSingle();
        (await _reader.GetRepoAsync("shop-search", "nope", ct)).Should().BeNull();
    }

    [Fact]
    public async Task Stores_and_returns_the_full_readme_and_finds_repos_by_its_text()
    {
        await SaveAsync(TwoRepos());
        var ct = TestContext.Current.CancellationToken;

        (await _reader.GetReadmeAsync("goals-api", ct)).Should().Contain("deployment notes");
        (await _reader.GetReadmeAsync("language-api", ct)).Should().BeNull();
        (await _reader.ListReposAsync("deployment notes", null, ct)).Select(r => r.Name).Should().Equal("goals-api");
    }

    [Fact]
    public async Task A_second_scan_records_what_changed_and_the_estate_and_extras_load()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = TwoRepos();
        await SaveAsync(first);
        (await _reader.GetChangesAsync(null, 50, ct)).Should().BeEmpty();

        var second = TwoRepos();
        second.Repos[0].Endpoints.Add(new EndpointFact("external", "POST", "/api/goals", "Goals.Api/GoalsController.cs"));
        second.Repos[0].DbAccess.Clear();
        second.Repos[0].Meta.Add(new RepoMetaFact("owner", "@org/goals", "CODEOWNERS"));
        second.Repos[1].Meta.Add(new RepoMetaFact("command", "dotnet run", "README.md"));
        await SaveAsync(second with { Repos = [.. second.Repos, new RepoFacts { Name = "new-repo" }] });

        var changes = await _reader.GetChangesAsync(null, 50, ct);
        changes.Should().Contain(c => c.Repo == "goals-api" && c.Kind == "endpoint" && c.ChangeType == "added" && c.Detail.Contains("/api/goals", StringComparison.Ordinal))
            .And.Contain(c => c.Repo == "goals-api" && c.Kind == "database" && c.ChangeType == "removed")
            .And.Contain(c => c.Repo == "new-repo" && c.Kind == "repo" && c.ChangeType == "added");

        var estate = await _reader.GetEstateAsync(ct);
        estate.Repos.Should().Contain("goals-api");
        estate.Links.Should().Contain(l => l.TargetRepo == "language-api");
        var detail = await _reader.GetRepoAsync("goals-api", ct);
        detail!.Role.Should().NotBeNull();
        detail.Meta.Should().Contain(m => m.Kind == "owner");
        (await _reader.GetGapsAsync(ct)).Single(g => g.Repo == "language-api").Gaps.Should().Contain(g => g.Contains("README", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Saved_answers_round_trip()
    {
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        var store = new SqliteSavedAnswerStore(factory);

        var id = await store.SaveAsync("who calls billing?", "## Answer", TestContext.Current.CancellationToken);
        var saved = await store.GetAsync(id, TestContext.Current.CancellationToken);

        saved!.Question.Should().Be("who calls billing?");
        saved.Markdown.Should().Be("## Answer");
        (await store.GetAsync("missing", TestContext.Current.CancellationToken)).Should().BeNull();
    }
}
