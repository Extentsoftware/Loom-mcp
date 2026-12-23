using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Discovery;
using Loom.Mcp.Host.Settings;
using Loom.Mcp.Tests.Settings;
using Loom.Mcp.Tests.Support;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace Loom.Mcp.Tests.Discovery;

public class DiscoveryPluginsTests
{
    private static readonly IFactExtractor[] All =
        [new ReadmeExtractor(), new HostingExtractor(), new ApiEndpointExtractor(), new DbAccessExtractor(), new KeyVaultSecretExtractor()];

    private static (DiscoveryPlugins Plugins, IConfigurationRoot Config) Create(params (string, string?)[] settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => s.Item1, s => s.Item2)).Build();
        return (new DiscoveryPlugins(All, config), config);
    }

    [Fact]
    public void Everything_is_on_by_default_in_registration_order()
    {
        var (plugins, _) = Create();

        plugins.Active().Select(e => e.GetType()).Should().Equal(All.Select(e => e.GetType()));
    }

    [Fact]
    public void A_plugin_switched_off_is_skipped_but_the_readme_cannot_be_switched_off()
    {
        var (plugins, _) = Create(("Discovery:key-vault-secrets:Enabled", "false"), ("Discovery:readme:Enabled", "false"));

        plugins.Active().Select(e => e.GetType()).Should().NotContain(typeof(KeyVaultSecretExtractor)).And.Contain(typeof(ReadmeExtractor));
    }

    [Fact]
    public void Saved_options_reach_the_configured_extractor()
    {
        var (plugins, _) = Create(("Discovery:api-endpoints:InternalMarkers", "admin"));
        var facts = new RepoFacts { Name = "x" };

        plugins.Active().OfType<ApiEndpointExtractor>().Single().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["a.cs"] = "app.MapGet(\"/admin/x\", () => 1);" }), facts);

        facts.Endpoints.Should().ContainSingle().Which.Visibility.Should().Be("internal");
    }

    [Fact]
    public void A_switched_off_plugin_can_still_be_tried_out()
    {
        var (plugins, _) = Create(("Discovery:hosting:Enabled", "false"));

        plugins.Configured("hosting").Should().NotBeNull();
        plugins.Configured("nope").Should().BeNull();
    }

    [Fact]
    public void Definitions_become_settings_grouped_by_plugin()
    {
        var (plugins, _) = Create();

        var definitions = plugins.Definitions();

        definitions.Should().Contain(d => d.Key == "Discovery:hosting:Enabled" && d.Group == "Discovery: Hosting and pipelines" && d.Kind == SettingKind.Bool);
        definitions.Should().Contain(d => d.Key == "Discovery:hosting:PipelinePatterns" && d.Kind == SettingKind.Patterns);
        definitions.Should().Contain(d => d.Key == "Discovery:db-access:OwnerRepoPrefix" && d.Kind == SettingKind.Text);
        definitions.Should().NotContain(d => d.Key == "Discovery:readme:Enabled");
        definitions.Select(d => d.Key).Should().OnlyHaveUniqueItems();
        definitions.Should().OnlyContain(d => !d.NeedsRestart && !d.Secret);
    }

    [Fact]
    public void The_fingerprint_changes_with_enablement_and_options_but_not_with_other_settings()
    {
        var (plugins, config) = Create();
        var before = plugins.Fingerprint();

        config["Chat:Deployment"] = "x";
        plugins.Fingerprint().Should().Be(before);

        config["Discovery:hosting:PipelinePatterns"] = "Jenkinsfile";
        var withOption = plugins.Fingerprint();
        withOption.Should().NotBe(before);

        config["Discovery:hosting:Enabled"] = "false";
        plugins.Fingerprint().Should().NotBe(withOption).And.HaveLength(16);
    }

    [Fact]
    public async Task The_scanner_runs_only_the_extractors_it_is_given()
    {
        var (plugins, _) = Create(("Discovery:hosting:Enabled", "false"));
        var scanner = new RepoScanner(All);
        var source = new OneRepo();

        var all = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);
        var active = await scanner.ScanAsync(source, TestContext.Current.CancellationToken, null, plugins.Active());

        all.Repos.Single().Hosting.Should().NotBeEmpty();
        active.Repos.Single().Hosting.Should().BeEmpty();
    }

    [Fact]
    public async Task Saving_a_plugin_setting_through_the_page_works_and_says_a_scan_is_needed()
    {
        var (plugins, _) = Create();
        using var h = new SettingsHarness(extra: plugins.Definitions());
        var access = h.AccessFor();
        access.Supply(h.Token.Generated);

        var ok = await h.Service.SaveAsync([new SettingEdit("Discovery:hosting:Enabled", "false"), new SettingEdit("Discovery:hosting:PipelinePatterns", "Jenkinsfile")], access);
        var bad = await h.Service.SaveAsync([new SettingEdit("Discovery:hosting:PipelinePatterns", "([unclosed")], access);

        ok.Saved.Should().BeTrue();
        ok.RestartNeeded.Should().BeFalse();
        ok.Notes.Should().ContainSingle(n => n.Contains("scan", StringComparison.OrdinalIgnoreCase));
        h.Configuration["Discovery:hosting:Enabled"].Should().Be("false");
        bad.Saved.Should().BeFalse();
        bad.Errors.Single().Should().Contain("line 1").And.Contain("regular expression");
    }

    [Fact]
    public void The_stamp_is_stale_only_after_the_rules_change_since_a_recorded_scan()
    {
        using var h = new SettingsHarness();
        h.Database.EnsureSchema();
        var (plugins, config) = Create();
        var stamp = new DiscoveryStamp(h.Database, plugins);

        stamp.IsStale().Should().BeFalse("no scan has recorded a stamp");
        stamp.Record(plugins.Fingerprint());
        stamp.IsStale().Should().BeFalse();
        config["Discovery:hosting:Enabled"] = "false";
        stamp.IsStale().Should().BeTrue();
        stamp.Record(plugins.Fingerprint());
        stamp.IsStale().Should().BeFalse();
    }

    [Fact]
    public async Task The_preview_shows_what_a_plugin_finds_and_refuses_without_access()
    {
        var (plugins, _) = Create(("Discovery:hosting:PipelinePatterns", "Jenkinsfile"));
        using var h = new SettingsHarness();
        var preview = new DiscoveryPreview(plugins, new OneRepo());
        var access = h.AccessFor();

        var denied = await preview.RunAsync(access, "hosting", "demo", TestContext.Current.CancellationToken);
        access.Supply(h.Token.Generated);
        var found = await preview.RunAsync(access, "hosting", "DEMO", TestContext.Current.CancellationToken);
        var unknownRepo = await preview.RunAsync(access, "hosting", "dem", TestContext.Current.CancellationToken);
        var unknownPlugin = await preview.RunAsync(access, "nope", "demo", TestContext.Current.CancellationToken);
        var empty = await preview.RunAsync(access, "api-endpoints", "demo", TestContext.Current.CancellationToken);

        denied.Ok.Should().BeFalse();
        found.Ok.Should().BeTrue();
        found.Facts.Should().Contain("container-image").And.Contain("Jenkinsfile");
        unknownRepo.Message.Should().Contain("Did you mean: demo");
        unknownPlugin.Ok.Should().BeFalse();
        empty.Message.Should().Contain("found nothing");
        empty.Facts.Should().BeNull();
    }

    private sealed class OneRepo : IRepoSource
    {
        public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RepoHandle>>(
            [
                new RepoHandle("demo", null, null, _ => Task.FromResult<IRepoFiles>(new FakeRepoFiles(new Dictionary<string, string> { ["Dockerfile"] = "FROM x", ["Jenkinsfile"] = "pipeline {}" }))),
            ]);
    }
}
