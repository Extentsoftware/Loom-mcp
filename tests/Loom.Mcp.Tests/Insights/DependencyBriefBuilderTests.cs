using System.Text.Json;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Persistence.Views;
using FluentAssertions;

namespace Loom.Mcp.Tests.Insights;

public class DependencyBriefBuilderTests
{
    private static DependencyView View(IReadOnlyList<InboundLink> calledBy, IReadOnlyList<SharedDbObject> shared) =>
        new("supplier-search", [], calledBy, [], shared);

    private static List<SharedDbObject> Shared(string repo, int objects) =>
        [.. Enumerable.Range(0, objects).Select(i => new SharedDbObject("table", $"dbo.T{i:000}", repo, "read"))];

    [Fact]
    public void Callers_are_grouped_by_repo_and_carry_a_short_summary()
    {
        var calledBy = new List<InboundLink>
        {
            new("adminappui", "searchEngineApiEndpoint", "https://x/a"),
            new("adminappui", "supplierSearchApiUrl", "https://x/b"),
            new("onboarding-api", "SupplierSearch:BaseUrl", "http://x"),
        };
        var summaries = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["adminappui"] = new string('a', 300),
            ["onboarding-api"] = "Onboarding API",
        };

        var brief = DependencyBriefBuilder.Build(View(calledBy, []), summaries);

        brief.CalledBy.Should().HaveCount(2);
        var admin = brief.CalledBy.Single(c => c.Repo == "adminappui");
        admin.ConfigKeys.Should().BeEquivalentTo(["searchEngineApiEndpoint", "supplierSearchApiUrl"]);
        admin.Summary.Should().EndWith("…");
        admin.Summary!.Length.Should().BeLessThan(150);
        brief.CalledBy.Single(c => c.Repo == "onboarding-api").Summary.Should().Be("Onboarding API");
    }

    [Fact]
    public void A_caller_with_no_known_summary_has_a_null_summary()
    {
        var brief = DependencyBriefBuilder.Build(View([new InboundLink("ghost-ui", "k", "u")], []), new Dictionary<string, string?>());

        brief.CalledBy.Single().Summary.Should().BeNull();
    }

    [Fact]
    public void Shared_database_objects_are_counted_per_repo_and_capped_with_a_note()
    {
        var rows = new List<SharedDbObject>();
        for (var r = 0; r < 20; r++)
        {
            rows.AddRange(Shared($"repo-{r:00}", 20 - r));
        }

        var brief = DependencyBriefBuilder.Build(View([], rows), new Dictionary<string, string?>(), topRepos: 15);

        brief.SharedDatabase.TotalRepos.Should().Be(20);
        brief.SharedDatabase.TopRepos.Should().HaveCount(15);
        brief.SharedDatabase.TopRepos[0].Should().Match<SharedRepoBrief>(r => r.Repo == "repo-00" && r.Objects == 20 && r.Examples.Count == 5);
        brief.SharedDatabase.Note.Should().Contain("15 of 20").And.Contain("catalogue_find_database_usage");
        brief.SharedDatabase.Objects.Should().BeNull();
    }

    [Fact]
    public void Nothing_is_hidden_when_every_repo_fits_and_the_full_list_is_available_on_request()
    {
        var rows = Shared("a-repo", 3);

        var brief = DependencyBriefBuilder.Build(View([], rows), new Dictionary<string, string?>(), allObjects: true);

        brief.SharedDatabase.Note.Should().BeNull();
        brief.SharedDatabase.TotalObjects.Should().Be(3);
        brief.SharedDatabase.Objects.Should().HaveCount(3);
    }

    [Fact]
    public void A_repo_sharing_hundreds_of_objects_stays_small()
    {
        var rows = new List<SharedDbObject>();
        for (var r = 0; r < 60; r++)
        {
            rows.AddRange(Shared($"repo-{r:00}", 13));
        }

        var brief = DependencyBriefBuilder.Build(View([], rows), new Dictionary<string, string?>());

        rows.Count.Should().Be(780);
        JsonSerializer.Serialize(brief).Length.Should().BeLessThan(JsonSerializer.Serialize(rows).Length / 5);
    }
}
