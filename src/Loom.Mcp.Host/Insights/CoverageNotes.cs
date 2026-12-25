using System.Globalization;
using System.Text.Json;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Insights;

/// <summary>Says how old and how complete the catalogue behind an answer is, so that "nothing found" is not read as "safe".</summary>
public static class CoverageNotes
{
    private const int FailuresShown = 5;
    private static readonly TimeSpan Stale = TimeSpan.FromDays(2);

    public static IReadOnlyList<string> For(ScanStatus status, DateTimeOffset now)
    {
        if (!DateTimeOffset.TryParse(status.FinishedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var finished))
        {
            return ["Nothing has been scanned yet, so an empty answer means nothing."];
        }

        var notes = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"Scanned {status.RepoCount} repo(s), last on {finished.UtcDateTime:yyyy-MM-dd HH:mm} UTC."),
        };
        if (now - finished > Stale)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"The scan is {(int)(now - finished).TotalDays} days old: later changes are not in this answer."));
        }

        if (status.FailureCount > 0)
        {
            var names = Failed(status.Failures);
            var more = status.FailureCount > names.Count ? ", and others" : string.Empty;
            notes.Add($"{status.FailureCount} repo(s) could not be scanned, so what they use is unknown: {string.Join(", ", names)}{more}.");
        }

        return notes;
    }

    private static List<string> Failed(string? failures)
    {
        try
        {
            return failures is null ? [] : [.. (JsonSerializer.Deserialize<List<ScanFailure>>(failures) ?? []).Select(f => f.Repo).Take(FailuresShown)];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
