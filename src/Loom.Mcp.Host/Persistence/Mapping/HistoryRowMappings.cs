using System.Globalization;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class HistoryRowMappings
{
    public static HistoryEntry ToHistoryEntry(this IDictionary<string, object?> row, ContributorAliases people) => new(
        RowReader.Text(row, "Repo"),
        RowReader.Text(row, "Sha"),
        DateTimeOffset.Parse(RowReader.Text(row, "At"), CultureInfo.InvariantCulture),
        people.Resolve(RowReader.Text(row, "Author")),
        RowReader.Text(row, "Subject"),
        RowReader.OptionalText(row, "Ticket"));
}
