using System.Text.RegularExpressions;

namespace Loom.Mcp.Host.Sources;

/// <summary>Maps an Azure DevOps environment name to a stage.</summary>
public static partial class EnvironmentStageMap
{
    public static string? StageOf(string environment, IReadOnlyList<string> stages, IReadOnlyDictionary<string, string> overrides)
    {
        if (overrides.TryGetValue(environment, out var mapped))
        {
            return stages.FirstOrDefault(s => s.Equals(mapped, StringComparison.OrdinalIgnoreCase)) ?? mapped;
        }

        var words = WordSplit().Split(environment).Where(w => w.Length > 0).ToList();
        return stages.FirstOrDefault(s => words.Exists(w => w.Equals(s, StringComparison.OrdinalIgnoreCase)));
    }

    [GeneratedRegex(@"[^A-Za-z0-9]+")]
    private static partial Regex WordSplit();
}
