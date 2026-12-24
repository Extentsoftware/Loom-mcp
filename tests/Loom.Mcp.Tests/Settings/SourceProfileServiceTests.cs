using FluentAssertions;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Settings;
using Loom.Mcp.Host.Sources;
using Microsoft.Extensions.Configuration;

namespace Loom.Mcp.Tests.Settings;

public class SourceProfileServiceTests
{
    private static SourceProfileService Service(SettingsHarness h) => new(h.Configuration, h.Database, h.Protector, h.Source, h.Service);

    private static async Task<SettingsAccess> UnlockedAsync(SettingsHarness h)
    {
        var access = h.AccessFor();
        access.Supply(h.Token.Generated).Should().BeTrue();
        (await access.EvaluateAsync()).Should().Be(AccessState.Granted);
        return access;
    }

    private static CatalogueOptions Bound(SettingsHarness h) => h.Configuration.GetSection("Catalogue").Get<CatalogueOptions>()!;

    private static ConnectionForm GitHub(string name, string token = "") => new() { Name = name, Type = "GitHub", Owner = "Acme", NewToken = token };

    private static GroupForm Group(string id, string from, params string[] repos) => new()
    {
        Id = id,
        Entries = [new GroupEntryForm { Source = from, All = repos.Length == 0, Repositories = [.. repos] }],
    };

    [Fact]
    public async Task A_token_is_stored_encrypted_and_reaches_the_groups_that_pick_from_its_source()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(GitHub("ACME", "ghp_secret"), true, access);
        await Service(h).SaveGroupAsync(Group("trading", "ACME", "one", "two"), true, access);

        var options = Bound(h);
        var group = options.Groups["trading"];
        var definition = SourceDefinition.From(options.With(group.Sources, "", "x.db")).Single();

        h.Database.ReadAll().Single(r => r.Key.EndsWith(":Token", StringComparison.Ordinal)).Value.Should().NotContain("ghp_secret");
        definition.Options.Repositories.Should().Equal("Acme/one", "Acme/two");
        definition.Options.Owner.Should().BeEmpty();
        definition.Credential()!.Token.Should().Be("ghp_secret");
        Service(h).Sources().Single().HasToken.Should().BeTrue();
    }

    [Fact]
    public async Task Taking_all_from_azure_devops_gives_one_source_per_project()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(new ConnectionForm { Name = "WORK", Type = "AzureDevOps", Organization = "org", Projects = "alpha\nbeta", NewToken = "pat" }, true, access);

        var options = Bound(h);
        var all = SourceDefinition.From(options.With(new() { ["WORK"] = new() { Connection = "WORK" } }, "", "x.db"));
        var some = SourceDefinition.From(options.With(new() { ["WORK"] = new() { Connection = "WORK", Repositories = ["beta/api"] } }, "", "x.db"));

        all.Select(d => d.Options.Project).Should().Equal("alpha", "beta");
        all[0].Credential()!.Pat.Should().Be("pat");
        some.Single().Options.Project.Should().Be("beta");
        some.Single().Options.Only.Should().Equal("api");
    }

    [Fact]
    public async Task A_saved_token_is_kept_until_the_address_it_was_entered_for_changes()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(GitHub("ACME", "ghp_secret"), true, access);

        await Service(h).SaveSourceAsync(GitHub("ACME"), false, access);
        var kept = Service(h).Sources().Single().HasToken;
        var moved = GitHub("ACME");
        moved.ApiUrl = "https://elsewhere.example.com/api/v3";
        await Service(h).SaveSourceAsync(moved, false, access);

        kept.Should().BeTrue();
        Service(h).Sources().Single().HasToken.Should().BeFalse();
    }

    [Fact]
    public async Task A_source_in_use_is_not_removed()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(GitHub("ACME"), true, access);
        await Service(h).SaveGroupAsync(Group("trading", "ACME"), true, access);

        (await Service(h).DeleteSourceAsync("ACME", access)).Saved.Should().BeFalse();
        (await Service(h).DeleteGroupAsync("trading", access)).Saved.Should().BeTrue();
        (await Service(h).DeleteSourceAsync("ACME", access)).Saved.Should().BeTrue();
        h.Database.ReadAll().Should().BeEmpty();
    }

    [Fact]
    public async Task A_source_without_a_token_does_not_borrow_the_shared_one()
    {
        using var h = new SettingsHarness(new()
        {
            ["Catalogue:GitHub:Token"] = "shared",
            ["Catalogue:GitHub:ApiUrl"] = "https://git.example.com/api/v3",
            ["Catalogue:AzureDevOps:Pat"] = "shared",
        });
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(GitHub("ACME"), true, access);
        await Service(h).SaveSourceAsync(new ConnectionForm { Name = "WORK", Type = "AzureDevOps", Organization = "org", Projects = "alpha" }, true, access);

        var options = Bound(h);
        var definitions = SourceDefinition.From(options.With(new() { ["ACME"] = new() { Connection = "ACME" }, ["WORK"] = new() { Connection = "WORK" } }, "", "x.db"));
        var github = GitHubRepoSourceFactory.OptionsFor(definitions[0]).GitHub;
        var azure = AzureDevOpsRepoSourceFactory.OptionsFor(definitions[1]).AzureDevOps;

        github.Token.Should().BeNull();
        github.ApiUrl.Should().Be(new GitHubOptions().ApiUrl);
        azure.Pat.Should().BeNull("no token means the app's managed identity");
    }

    [Fact]
    public async Task The_default_group_is_one_of_the_groups_and_travels_with_the_profile()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(GitHub("ACME"), true, access);
        await Service(h).SaveGroupAsync(Group("trading", "ACME"), true, access);

        (await Service(h).SetDefaultGroupAsync("nobody", access)).Saved.Should().BeFalse();
        (await Service(h).SetDefaultGroupAsync("TRADING", access)).Saved.Should().BeTrue();
        var exported = await Service(h).ExportAsync(access);

        Bound(h).DefaultGroup.Should().Be("trading");
        using var other = new SettingsHarness();
        (await Service(other).ImportAsync(exported!, await UnlockedAsync(other))).Saved.Should().BeTrue();
        Service(other).DefaultGroup.Should().Be("trading");
    }

    [Fact]
    public async Task Values_saved_for_retired_settings_are_listed_and_removed_on_request()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        h.Database.EnsureSchema();
        h.Database.Upsert("Catalogue:GitHub:Token", h.Protector.Protect("old"), true, "test");
        h.Database.Upsert("Chat:Deployment", "gpt", false, "test");

        h.Service.RetiredSaved().Should().Equal("Catalogue:GitHub:Token");
        (await h.Service.RemoveRetiredAsync(h.AccessFor())).Should().BeFalse();
        (await h.Service.RemoveRetiredAsync(access)).Should().BeTrue();

        h.Database.ReadAll().Select(r => r.Key).Should().Equal("Chat:Deployment");
    }

    [Theory]
    [InlineData("default", "ACME")]
    [InlineData("my group", "ACME")]
    [InlineData("trading", "NOBODY")]
    public async Task A_group_that_would_not_start_or_scan_is_not_saved(string id, string from)
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await Service(h).SaveSourceAsync(GitHub("ACME"), true, access);

        (await Service(h).SaveGroupAsync(Group(id, from), true, access)).Saved.Should().BeFalse();
        Service(h).RepositoryGroups().Should().BeEmpty();
    }

    [Fact]
    public async Task An_export_holds_no_token_and_imports_into_an_empty_server()
    {
        using var from = new SettingsHarness();
        var access = await UnlockedAsync(from);
        await Service(from).SaveSourceAsync(GitHub("ACME", "ghp_secret"), true, access);
        await Service(from).SaveSourceAsync(new ConnectionForm { Name = "PERSONAL", Type = "Local", Root = @"c:\data\personal" }, true, access);
        var group = Group("fun", "ACME", "Reports");
        group.Entries.Add(new GroupEntryForm { Source = "PERSONAL" });
        await Service(from).SaveGroupAsync(group, true, access);

        var json = await Service(from).ExportAsync(access);
        using var to = new SettingsHarness();
        var result = await Service(to).ImportAsync(json!, await UnlockedAsync(to));

        json.Should().NotContain("ghp_secret").And.NotContainEquivalentOf("token");
        result.Saved.Should().BeTrue();
        Service(to).Sources().Select(s => s.Name).Should().Equal("ACME", "PERSONAL");
        var entries = Service(to).RepositoryGroups().Single().Entries;
        entries.Single(e => e.Source == "ACME").Repositories.Should().Equal("Reports");
        entries.Single(e => e.Source == "PERSONAL").All.Should().BeTrue();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"sources":{"ACME":{"type":"GitHub","owner":"acme","token":"ghp_x"}}}""")]
    [InlineData("""{"sources":{"ACME":{"type":"GitHub","owner":"acme"}},"groups":{"a":{"sources":{"NOBODY":{}}}}}""")]
    public async Task An_import_with_anything_wrong_writes_nothing(string json)
    {
        using var h = new SettingsHarness();

        var result = await Service(h).ImportAsync(json, await UnlockedAsync(h));

        result.Saved.Should().BeFalse();
        h.Database.ReadAll().Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_with_its_sources_spelled_out_in_a_file_is_shown_but_not_changed()
    {
        using var h = new SettingsHarness(new() { ["Catalogue:Groups:old:Sources:picked:Type"] = "Local" });
        var access = await UnlockedAsync(h);

        var shown = Service(h).RepositoryGroups().Single();

        shown.Editable.Should().BeFalse();
        shown.Removable.Should().BeFalse();
        (await Service(h).DeleteGroupAsync("old", access)).Saved.Should().BeFalse();
    }

    [Fact]
    public async Task Someone_without_access_changes_and_exports_nothing()
    {
        using var h = new SettingsHarness();

        (await Service(h).SaveSourceAsync(GitHub("ACME"), true, h.AccessFor())).Saved.Should().BeFalse();
        (await Service(h).ExportAsync(h.AccessFor())).Should().BeNull();
        h.Database.ReadAll().Should().BeEmpty();
    }

    private sealed class Folder(params string[] names) : IRepoSourceFactory, IRepoSource
    {
        public string Type => "Local";

        public IRepoSource Create(SourceDefinition definition) => this;

        public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RepoHandle>>([.. names.Select(n => new RepoHandle(n, null, null, _ => throw new NotSupportedException()))]);
    }

    private static ConfiguredRepoSource Scan(Folder folder, params string[] picks)
    {
        var options = new CatalogueOptions
        {
            Connections = new() { ["HOME"] = new ConnectionOptions { Type = "Local", Root = "x" } },
            Sources = new() { ["HOME"] = new SourceOptions { Connection = "HOME", Repositories = [.. picks] } },
        };
        return new ConfiguredRepoSource(Microsoft.Extensions.Options.Options.Create(options), [folder]);
    }

    [Fact]
    public async Task Only_the_picked_repos_of_a_folder_are_scanned_and_a_missing_one_is_named()
    {
        var folder = new Folder("alpha", "beta");

        var picked = await Scan(folder, "Beta").ListAsync(TestContext.Current.CancellationToken);
        var missing = () => Scan(folder, "gamma").ListAsync(TestContext.Current.CancellationToken);

        picked.Select(h => h.Name).Should().Equal("beta");
        (await missing.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("gamma");
    }
}
