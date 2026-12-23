using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>Reads owners from a CODEOWNERS file. Only what the file states is recorded.</summary>
public sealed class OwnershipExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "ownership",
        "Ownership (CODEOWNERS)",
        "Reads owners from a CODEOWNERS file. Only what the file states is recorded.",
        [
            new("ExtraLocations", "Extra CODEOWNERS locations", "Paths (one per line) to look in besides CODEOWNERS, .github/CODEOWNERS, docs/CODEOWNERS and .azuredevops/CODEOWNERS.", ExtractorOptionKind.List),
        ]);

    private readonly string[] _locations;

    public OwnershipExtractor()
        : this(ExtractorSettings.Empty)
    {
    }

    private OwnershipExtractor(ExtractorSettings settings)
    {
        _locations = [.. Locations, .. settings.Lines("ExtraLocations")];
    }

    public ExtractorInfo Info => Description;

    public IFactExtractor Configure(ExtractorSettings settings) => new OwnershipExtractor(settings);

    private static readonly string[] Locations = ["CODEOWNERS", ".github/CODEOWNERS", "docs/CODEOWNERS", ".azuredevops/CODEOWNERS"];

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var path = _locations.FirstOrDefault(l => files.Paths.Contains(l, StringComparer.OrdinalIgnoreCase));
        var text = path is null ? null : files.ReadText(path);
        if (text is null)
        {
            return;
        }

        var owners = text.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .SelectMany(l => l.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Skip(1))
            .Where(t => t.StartsWith('@') || t.Contains('@', StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10);
        foreach (var owner in owners)
        {
            facts.Meta.Add(new RepoMetaFact("owner", owner, path!));
        }
    }
}
