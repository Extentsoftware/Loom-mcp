using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>Records which files have tests, going only by the usual naming: OrderServiceTests.cs tests OrderService.</summary>
public sealed partial class TestFileExtractor : IDiscoveryPlugin
{
    public const string MetaKind = "test";

    private static readonly ExtractorInfo Description = new(
        "tests",
        "Tests (by file name)",
        "Finds test files named after what they test (OrderServiceTests.cs, orders.spec.ts), so that impact answers can name them.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        foreach (var path in files.Paths.Where(p => !RepoPathFilter.IsIgnored(p)).Order(StringComparer.Ordinal))
        {
            var match = TestNameRegex().Match(RepoPathFilter.FileName(path));
            if (match.Success)
            {
                facts.Meta.Add(new RepoMetaFact(MetaKind, match.Groups["subject"].Value, path));
            }
        }
    }

    [GeneratedRegex(@"^(?<subject>\w+?)(?:(?:Unit|Integration)?(?:Tests?|Specs?)\.cs|(?:\.(?:test|spec))\.[tj]sx?)$")]
    private static partial Regex TestNameRegex();
}
