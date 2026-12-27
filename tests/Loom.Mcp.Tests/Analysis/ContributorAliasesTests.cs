using FluentAssertions;
using Loom.Mcp.Core.Analysis;
using Xunit;

namespace Loom.Mcp.Tests.Analysis;

public sealed class ContributorAliasesTests
{
    [Fact]
    public void Names_that_point_at_each_other_resolve_to_one_person()
    {
        var aliases = ContributorAliases.Parse("Sam = Sammy\nSammy = Sam\nsl = Sammy");

        List<string> names = ["Sam", "Sammy", "sl"];

        names.Select(aliases.Resolve).Should().AllBe("Sam");
    }
}
