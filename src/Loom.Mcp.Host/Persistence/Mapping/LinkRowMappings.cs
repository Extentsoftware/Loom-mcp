using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class LinkRowMappings
{
    public static ServiceLinkFact ToServiceLinkFact(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "ConfigKey"),
            RowReader.Text(row, "Url"),
            RowReader.OptionalText(row, "TargetRepo"),
            RowReader.Text(row, "SourceFile"),
            (int)RowReader.Number(row, "Line"),
            RowReader.OptionalText(row, "ResolvedBy"),
            RowReader.OptionalText(row, "Candidates"));

    public static InboundLink ToInboundLink(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "Repo"),
            RowReader.Text(row, "ConfigKey"),
            RowReader.Text(row, "Url"),
            RowReader.OptionalText(row, "SourceFile"),
            (int)RowReader.Number(row, "Line"),
            RowReader.OptionalText(row, "ResolvedBy"));

    public static EstateLink ToEstateLink(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "Repo"),
            RowReader.OptionalText(row, "TargetRepo"),
            RowReader.Text(row, "ConfigKey"),
            RowReader.Text(row, "SourceFile"),
            (int)RowReader.Number(row, "Line"),
            RowReader.OptionalText(row, "ResolvedBy"),
            RowReader.OptionalText(row, "Candidates"));

    public static EstateDbUse ToEstateDbUse(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "Repo"),
            RowReader.Text(row, "ObjectType"),
            RowReader.Text(row, "ObjectName"),
            RowReader.Text(row, "Operation"),
            RowReader.OptionalText(row, "SourceFile"));
}
