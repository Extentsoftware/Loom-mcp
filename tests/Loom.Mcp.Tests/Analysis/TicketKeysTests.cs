using FluentAssertions;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Tests.Analysis;

public class TicketKeysTests
{
    [Theory]
    [InlineData("VEL-410 | OpportunityApi | add residency", "VEL-410")]
    [InlineData("Merged PR 812: feature/ATS-6201-return-499", "ATS-6201")]
    [InlineData("Fix totals (TO-683)\n\nAlso closes BWE-12.", "TO-683,BWE-12")]
    [InlineData("ATS-1 and again ATS-1", "ATS-1")]
    public void Keys_are_read_from_anywhere_in_a_message(string message, string expected) =>
        TicketKeys.Find(message).Should().Equal(expected.Split(','));

    [Theory]
    [InlineData("Bump package for CVE-2026-1234")]
    [InlineData("Use SHA-256 and UTF-8, see RFC-7231 and ISO-8601")]
    [InlineData("advisory GHSA-1234 at UTC-5")]
    [InlineData("guid 3F2A-9921 version v1-2 and abc-12")]
    [InlineData("")]
    public void Look_alikes_are_not_keys(string message) => TicketKeys.Find(message).Should().BeEmpty();

    [Fact]
    public void With_prefixes_only_those_projects_count() =>
        TicketKeys.Find("VEL-1 ABC-2 ats-3", new HashSet<string>(["VEL", "ATS"], StringComparer.OrdinalIgnoreCase)).Should().Equal("VEL-1");

    [Fact]
    public void A_prefix_list_is_read_from_a_setting()
    {
        TicketKeys.ParsePrefixes(" vel; ATS ;").Should().BeEquivalentTo("vel", "ATS");
        TicketKeys.ParsePrefixes(" ").Should().BeEmpty();
    }
}
