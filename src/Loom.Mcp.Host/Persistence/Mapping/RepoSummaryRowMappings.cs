using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class RepoSummaryRowMappings
{
    public static RepoSummaryRow ToRepoSummaryRow(this IDictionary<string, object?> row) => new(
        RowReader.Text(row, nameof(RepoSummaryRow.Name)),
        RowReader.OptionalText(row, nameof(RepoSummaryRow.Url)),
        RowReader.OptionalText(row, nameof(RepoSummaryRow.Branch)),
        RowReader.OptionalText(row, nameof(RepoSummaryRow.ReadmeSummary)),
        RowReader.OptionalText(row, nameof(RepoSummaryRow.HostingKinds)),
        RowReader.Number(row, nameof(RepoSummaryRow.Endpoints)),
        RowReader.Number(row, nameof(RepoSummaryRow.DatabaseObjects)),
        RowReader.Number(row, nameof(RepoSummaryRow.BusLinks)),
        RowReader.OptionalText(row, nameof(RepoSummaryRow.Source)));

    public static RepoSummary ToSummary(this RepoSummaryRow row) => new(
        row.Name,
        row.Url,
        row.Branch,
        row.ReadmeSummary,
        string.IsNullOrEmpty(row.HostingKinds) ? [] : row.HostingKinds.Split(','),
        checked((int)row.Endpoints),
        checked((int)row.DatabaseObjects),
        checked((int)row.BusLinks))
    {
        Source = row.Source,
    };
}
