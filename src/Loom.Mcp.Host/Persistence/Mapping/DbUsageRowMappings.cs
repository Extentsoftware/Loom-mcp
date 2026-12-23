using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class DbUsageRowMappings
{
    public static DbUsageRow ToDbUsageRow(this IDictionary<string, object?> row) => new(
        RowReader.Text(row, nameof(DbUsageRow.Repo)),
        RowReader.Text(row, nameof(DbUsageRow.ObjectType)),
        RowReader.Text(row, nameof(DbUsageRow.ObjectName)),
        RowReader.Text(row, nameof(DbUsageRow.Operation)),
        RowReader.Number(row, nameof(DbUsageRow.FileCount)),
        RowReader.Text(row, nameof(DbUsageRow.ExampleFile)));

    public static DbUsageHit ToHit(this DbUsageRow row) =>
        new(row.Repo, row.ObjectType, row.ObjectName, row.Operation, checked((int)row.FileCount), row.ExampleFile);
}
