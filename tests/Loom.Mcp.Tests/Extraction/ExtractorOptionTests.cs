using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

/// <summary>What each plugin option changes, and that doing nothing changes nothing.</summary>
public class ExtractorOptionTests
{
    private static ExtractorSettings Saved(params (string Key, string Value)[] values) =>
        new(values.ToDictionary(v => v.Key, v => v.Value));

    private static RepoFacts Run(IFactExtractor extractor, string repo, Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = repo };
        extractor.Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    private static IFactExtractor Tuned<T>(params (string Key, string Value)[] values)
        where T : IDiscoveryPlugin, new() => new T().Configure(Saved(values));

    [Fact]
    public void Internal_markers_replace_the_built_in_word()
    {
        var files = new Dictionary<string, string>
        {
            ["src/Program.cs"] = "app.MapGet(\"/api/admin/users\", () => 1);\napp.MapGet(\"/api/internal/ping\", () => 1);",
        };

        var builtIn = Run(new ApiEndpointExtractor(), "x", files).Endpoints.ToDictionary(e => e.Route, e => e.Visibility);
        var tuned = Run(Tuned<ApiEndpointExtractor>(("InternalMarkers", "admin\nprivate")), "x", files).Endpoints.ToDictionary(e => e.Route, e => e.Visibility);

        builtIn.Should().Contain("/api/admin/users", "external").And.Contain("/api/internal/ping", "internal");
        tuned.Should().Contain("/api/admin/users", "internal").And.Contain("/api/internal/ping", "external");
    }

    [Fact]
    public void The_database_repo_prefix_and_extra_ignored_schemas_are_honoured()
    {
        var files = new Dictionary<string, string>
        {
            ["Sql/T.sql"] = "CREATE TABLE app.Orders (Id int);\nCREATE TABLE audit.Log (Id int);",
        };

        Run(new DbAccessExtractor(), "database-orders", files).DbAccess.Should().BeEmpty("only db-* repos own tables by default");
        var tuned = Run(Tuned<DbAccessExtractor>(("OwnerRepoPrefix", "database-"), ("ExtraIgnoredSchemas", "audit")), "database-orders", files);

        tuned.DbAccess.Select(f => f.ObjectName).Should().BeEquivalentTo("app.Orders");
    }

    [Fact]
    public void Extra_codeowners_locations_are_searched()
    {
        var files = new Dictionary<string, string> { ["OWNERS"] = "* @team/core" };

        Run(new OwnershipExtractor(), "x", files).Meta.Should().BeEmpty();
        Run(Tuned<OwnershipExtractor>(("ExtraLocations", "OWNERS")), "x", files).Meta.Should().ContainSingle(m => m.Value == "@team/core");
    }

    [Fact]
    public void Extra_command_prefixes_keep_other_toolchains_and_extra_sections_are_skipped()
    {
        var files = new Dictionary<string, string>
        {
            ["README.md"] = "# X\n\n```bash\ncargo build --release\ndotnet run\n```\n",
            ["appsettings.json"] = "{\"Telemetry\":{},\"BillingApi\":{}}",
        };

        var builtIn = Run(new RunFactsExtractor(), "x", files).Meta;
        var tuned = Run(Tuned<RunFactsExtractor>(("ExtraCommandPrefixes", "cargo"), ("ExtraIgnoredSections", "Telemetry")), "x", files).Meta;

        builtIn.Select(m => m.Value).Should().Contain("dotnet run").And.NotContain("cargo build --release").And.Contain("Telemetry");
        tuned.Select(m => m.Value).Should().Contain("cargo build --release").And.NotContain("Telemetry").And.Contain("BillingApi");
    }

    [Fact]
    public void Github_workflows_count_as_pipelines_without_any_setting()
    {
        var files = new Dictionary<string, string> { [".github/workflows/ci.yml"] = "name: ci\non: push\n" };

        Run(new RunFactsExtractor(), "x", files).Meta.Should().Contain(m => m.Kind == "pipeline" && m.Value == ".github/workflows/ci.yml");
        Run(new HostingExtractor(), "x", files).Hosting.Should().Contain(new HostingFact("github-actions", ".github/workflows/ci.yml"));
    }

    [Fact]
    public void Extra_pipeline_patterns_match_other_ci_systems_and_a_bad_pattern_is_ignored()
    {
        var files = new Dictionary<string, string> { ["Jenkinsfile"] = "pipeline {}", [".circleci/config.yml"] = "version: 2" };

        Run(new HostingExtractor(), "x", files).Hosting.Should().NotContain(h => h.Kind == "pipeline");
        var tuned = Run(Tuned<HostingExtractor>(("PipelinePatterns", "(^|/)Jenkinsfile$\n^\\.circleci/\n([unclosed")), "x", files).Hosting;

        tuned.Where(h => h.Kind == "pipeline").Select(h => h.Evidence).Should().BeEquivalentTo("Jenkinsfile", ".circleci/config.yml");
    }

    [Fact]
    public void Extra_frontend_file_prefixes_are_read()
    {
        var files = new Dictionary<string, string> { ["web/env.js"] = "window.env = { billingUrl: \"https://billing.example.com/api\" };" };

        Run(new FrontendConfigExtractor(), "x", files).ServiceLinks.Should().BeEmpty();
        Run(Tuned<FrontendConfigExtractor>(("ExtraFilePrefixes", "env")), "x", files).ServiceLinks.Should().ContainSingle(l => l.Url == "https://billing.example.com/api");
    }

    [Fact]
    public void Nothing_saved_behaves_exactly_like_the_plain_extractor()
    {
        var files = new Dictionary<string, string>
        {
            ["src/Program.cs"] = "app.MapGet(\"/api/internal/ping\", () => 1);",
            ["Dockerfile"] = "FROM x",
        };

        Run(new ApiEndpointExtractor().Configure(ExtractorSettings.Empty), "x", files).Should().BeEquivalentTo(Run(new ApiEndpointExtractor(), "x", files));
        Run(new HostingExtractor().Configure(ExtractorSettings.Empty), "x", files).Should().BeEquivalentTo(Run(new HostingExtractor(), "x", files));
    }

    [Fact]
    public void Every_plugin_has_a_unique_kebab_case_id_a_name_and_option_keys_that_are_plain_words()
    {
        var plugins = typeof(IDiscoveryPlugin).Assembly.GetTypes()
            .Where(t => typeof(IDiscoveryPlugin).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            .Select(t => (IDiscoveryPlugin)Activator.CreateInstance(t)!)
            .ToList();

        plugins.Should().HaveCount(15);
        plugins.Select(p => p.Info.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z]+(-[a-z]+)*$"));
        plugins.Should().OnlyContain(p => p.Info.Name.Length > 0 && p.Info.Description.Length > 0);
        plugins.SelectMany(p => p.Info.Options).Select(o => o.Key).Should().OnlyContain(k => System.Text.RegularExpressions.Regex.IsMatch(k, "^[A-Za-z]+$") && k != "Enabled");
        plugins.Single(p => p.Info.Id == "readme").Info.CanDisable.Should().BeFalse();
    }

    [Fact]
    public void Settings_read_numbers_and_lists_with_fallbacks()
    {
        var settings = Saved(("N", "7"), ("Bad", "x"), ("L", "a; b\nc\r\n d "));

        settings.Number("N", 1).Should().Be(7);
        settings.Number("Bad", 3).Should().Be(3);
        settings.Number("Missing", 9).Should().Be(9);
        settings.Lines("L").Should().Equal("a", "b", "c", "d");
        settings.Text("Missing", "fb").Should().Be("fb");
    }
}
