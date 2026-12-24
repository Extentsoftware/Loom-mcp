using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using Loom.Mcp.Tests.Support;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace Loom.Mcp.Tests.Sources;

public class MultiSourceTests
{
    private sealed class FakeFactory(Func<SourceDefinition, string[]> names) : IRepoSourceFactory, IRepoSource
    {
        private string[] _names = [];

        public string Type => "Fake";

        public IRepoSource Create(SourceDefinition definition) => new FakeFactory(names) { _names = names(definition) };

        public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RepoHandle>>([.. _names.Select(n => new RepoHandle(n, null, null, _ => throw new NotSupportedException()))]);
    }

    private static ConfiguredRepoSource Source(CatalogueOptions options, IRepoSourceFactory factory) =>
        new(Microsoft.Extensions.Options.Options.Create(options), [factory]);

    private static CatalogueOptions Two() => new()
    {
        Sources = new(StringComparer.OrdinalIgnoreCase) { ["second"] = new() { Type = "fake" }, ["first"] = new() { Type = "Fake" } },
    };

    [Fact]
    public async Task Lists_every_source_in_id_order_and_marks_where_each_repo_came_from()
    {
        var factory = new FakeFactory(d => d.Id == "first" ? ["goals-api", "shared"] : ["shared"]);

        var handles = await Source(Two(), factory).ListAsync(TestContext.Current.CancellationToken);

        handles.Select(h => h.SourceId).Should().Equal("first", "first", "second");
        RepoKey.For(handles).Should().Equal("goals-api", "shared@first", "shared@second");
    }

    [Fact]
    public async Task A_source_that_cannot_be_listed_fails_the_whole_listing_and_is_named()
    {
        var factory = new FakeFactory(d => d.Id == "second" ? throw new InvalidOperationException("token expired") : ["a"]);

        var act = () => Source(Two(), factory).ListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("second").And.Contain("token expired");
    }

    [Fact]
    public async Task An_unknown_type_is_reported_with_the_types_there_are()
    {
        var options = new CatalogueOptions { Sources = new() { ["x"] = new() { Type = "Svn" } } };

        var act = () => Source(options, new FakeFactory(_ => [])).ListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Svn").And.Contain("Fake");
    }

    [Theory]
    [InlineData("a@b")]
    [InlineData("a/b")]
    public void A_source_id_that_would_break_a_repo_name_is_refused(string id)
    {
        var act = () => SourceDefinition.From(new CatalogueOptions { Sources = new() { [id] = new() } });

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Without_a_source_list_the_older_settings_describe_one_source()
    {
        var single = SourceDefinition.From(new CatalogueOptions { Source = "azuredevops", AzureDevOps = new() { Organization = "o", Project = "p" } });

        single.Should().ContainSingle().Which.Options.Should().BeEquivalentTo(new { Type = "AzureDevOps", Organization = "o", Project = "p" }, o => o.ExcludingMissingMembers());
    }

    [Fact]
    public void Sources_and_credentials_bind_from_configuration_keys()
    {
        var bound = Bind(
            ("Sources:shop:Type", "AzureDevOps"), ("Sources:shop:Project", "shop"),
            ("Sources:other:Type", "AzureDevOps"), ("Sources:other:Project", "other"), ("Sources:other:Credential", "Second"),
            ("Credentials:second:Pat", "p2"), ("AzureDevOps:Organization", "org"), ("AzureDevOps:Pat", "shared"));

        var options = SourceDefinition.From(bound).Select(AzureDevOpsRepoSourceFactory.OptionsFor).ToList();

        options.Select(o => (o.AzureDevOps.Organization, o.AzureDevOps.Project, o.AzureDevOps.Pat))
            .Should().Equal(("org", "other", "p2"), ("org", "shop", "shared"));
    }

    [Fact]
    public void Configured_stages_replace_the_default_ones()
    {
        Bind(("AzureDevOps:Stages:0", "DEV"), ("AzureDevOps:Stages:1", "PDN")).AzureDevOps.StageList.Should().Equal("DEV", "PDN");
        Bind().AzureDevOps.StageList.Should().Equal("DEV", "UAT", "PROD");
    }

    [Fact]
    public void The_shared_github_token_is_not_sent_to_another_server()
    {
        var bound = Bind(
            ("GitHub:Token", "shared"),
            ("Sources:public:Type", "GitHub"), ("Sources:public:Owner", "me"),
            ("Sources:work:Type", "GitHub"), ("Sources:work:Owner", "team"), ("Sources:work:ApiUrl", "https://git.example.com/api/v3"));

        SourceDefinition.From(bound).Select(d => GitHubRepoSourceFactory.OptionsFor(d).GitHub.Token).Should().Equal("shared", null);
    }

    [Fact]
    public void A_github_credential_without_a_token_is_an_error_not_an_anonymous_listing()
    {
        var bound = Bind(("Sources:mine:Type", "GitHub"), ("Sources:mine:Owner", "me"), ("Sources:mine:Credential", "typo"));

        var act = () => GitHubRepoSourceFactory.OptionsFor(SourceDefinition.From(bound).Single());

        act.Should().Throw<InvalidOperationException>().WithMessage("*typo*");
    }

    private static CatalogueOptions Bind(params (string Key, string Value)[] settings)
    {
        var options = new CatalogueOptions();
        new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)).Build().Bind(options);
        return options;
    }
}
