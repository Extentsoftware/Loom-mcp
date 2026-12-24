using Loom.Mcp.Host.Rendering;
using FluentAssertions;

namespace Loom.Mcp.Tests.Rendering;

public class SourceUrlsTests
{
    [Theory]
    [InlineData("https://dev.azure.com/o/p/_git/r", "main", "https://dev.azure.com/o/p/_git/r?path=/src/A%20b.cs&version=GBmain")]
    [InlineData("https://github.com/me/r", "main", "https://github.com/me/r/blob/main/src/A%20b.cs")]
    [InlineData("https://github.com/me/r.git", "feature/x", "https://github.com/me/r/blob/feature/x/src/A%20b.cs")]
    [InlineData("https://bitbucket.org/me/r.git", null, "https://bitbucket.org/me/r/src/HEAD/src/A%20b.cs")]
    public void Builds_the_address_each_host_uses(string repo, string? branch, string expected) =>
        SourceUrls.File(repo, branch, "src/A b.cs").Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("git@github.com:me/r.git")]
    public void Without_a_web_address_there_is_no_link(string? repo) => SourceUrls.File(repo, "main", "a.cs").Should().BeNull();
}
