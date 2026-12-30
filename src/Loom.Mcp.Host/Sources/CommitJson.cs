using System.Globalization;
using System.Text.Json;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Sources;

/// <summary>Reads one page of commits from GitHub or Azure DevOps. Count is every entry on the page, merges included, for paging.</summary>
public static class CommitJson
{
    public static (IReadOnlyList<CommitFact> Commits, int Count) GitHub(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var commits = new List<CommitFact>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var merge = item.TryGetProperty("parents", out var parents) && parents.GetArrayLength() > 1;
            var bot = item.TryGetProperty("author", out var user) && user.ValueKind == JsonValueKind.Object && Text(user, "type") == "Bot";
            if (!bot && item.TryGetProperty("commit", out var commit) && Author(commit) is { } fact)
            {
                commits.Add(fact with { Sha = Text(item, "sha") ?? string.Empty, Message = Text(commit, "message") ?? string.Empty, IsMerge = merge, CommittedAt = Committed(commit) });
            }
        }

        return (commits, doc.RootElement.GetArrayLength());
    }

    public static (IReadOnlyList<CommitFact> Commits, int Count) AzureDevOps(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var value = doc.RootElement.GetProperty("value");
        var commits = new List<CommitFact>();
        foreach (var item in value.EnumerateArray())
        {
            // The list has no parents, so a merge is told by git's own message. "Merged PR n" is left in: a squashed
            // pull request reads that way and is real work.
            var comment = Text(item, "comment") ?? string.Empty;
            var merge = comment.StartsWith("Merge branch", StringComparison.Ordinal)
                || comment.StartsWith("Merge remote-tracking", StringComparison.Ordinal)
                || comment.StartsWith("Merge pull request", StringComparison.Ordinal);
            if (Author(item) is { } fact)
            {
                commits.Add(fact with { Sha = Text(item, "commitId") ?? string.Empty, Message = comment, IsMerge = merge, CommittedAt = Committed(item) });
            }
        }

        return (commits, value.GetArrayLength());
    }

    private static CommitFact? Author(JsonElement commit) =>
        commit.TryGetProperty("author", out var author) && author.ValueKind == JsonValueKind.Object
        && Text(author, "name") is { Length: > 0 } name
        && DateTimeOffset.TryParse(Text(author, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? new CommitFact(name, Text(author, "email"), at)
            : null;

    private static DateTimeOffset? Committed(JsonElement commit) =>
        commit.TryGetProperty("committer", out var committer) && committer.ValueKind == JsonValueKind.Object
        && DateTimeOffset.TryParse(Text(committer, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? at
            : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
