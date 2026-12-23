using Loom.Mcp.Host.Chat;
using FluentAssertions;

namespace Loom.Mcp.Tests.Chat;

public class MentionExtractorTests
{
    private static readonly HashSet<string> Known = new(["billing-api", "web-bff"], StringComparer.OrdinalIgnoreCase);

    private static string? Known_(string name) => Known.TryGetValue(name, out var actual) ? actual : null;

    [Fact]
    public void Collects_known_repos_database_objects_and_topics_from_a_result_and_ignores_unknown_names()
    {
        var mentions = new ChatMentions();
        const string result = """
            {"summary":{"name":"Billing-Api"},
             "dbAccess":[{"objectType":"table","objectName":"billing.Invoices"},{"objectType":"database","objectName":"(unnamed)"}],
             "busLinks":[{"direction":"publishes","topic":"billing.events"}],
             "serviceLinks":[{"targetRepo":"web-bff"},{"targetRepo":"not-a-repo"}]}
            """;

        MentionExtractor.Collect(null, result, Known_, mentions);

        mentions.Repos.Should().BeEquivalentTo("billing-api", "web-bff");
        mentions.DbObjects.Should().ContainSingle().Which.ObjectName.Should().Be("billing.Invoices");
        mentions.Topics.Should().Equal("billing.events");
    }

    [Fact]
    public void Reads_json_wrapped_in_an_mcp_text_result_and_the_name_argument()
    {
        var mentions = new ChatMentions();
        var wrapped = System.Text.Json.JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = """{"groups":[{"topics":["a.topic"],"publishers":[{"repo":"web-bff"}]}]}""" } } });

        MentionExtractor.Collect(new Dictionary<string, string?> { ["name"] = "billing-api" }, wrapped, Known_, mentions);

        mentions.Repos.Should().BeEquivalentTo("billing-api", "web-bff");
        mentions.Topics.Should().Equal("a.topic");
    }
}
