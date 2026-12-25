using System.Globalization;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class ContributorRowMappings
{
    public static ContributorFact ToContributorFact(this IDictionary<string, object?> row) => new(
        RowReader.Text(row, "Name"),
        (int)RowReader.Number(row, "Commits"),
        (int)RowReader.Number(row, "RecentCommits"),
        DateTimeOffset.Parse(RowReader.Text(row, "LastCommit"), CultureInfo.InvariantCulture));
}
