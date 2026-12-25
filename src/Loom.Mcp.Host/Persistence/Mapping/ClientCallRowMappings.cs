using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class ClientCallRowMappings
{
    public static EndpointFact ToEndpointFact(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "Visibility"),
            RowReader.Text(row, "Method"),
            RowReader.Text(row, "Route"),
            RowReader.Text(row, "SourceFile"),
            (int)RowReader.Number(row, "Line"));

    public static EstateClientCall ToEstateClientCall(this IDictionary<string, object?> row) =>
        new(RowReader.Text(row, "Repo"), new ClientCallFact(
            RowReader.Text(row, "ClientType"),
            RowReader.Text(row, "Method"),
            RowReader.OptionalText(row, "Route"),
            RowReader.OptionalText(row, "ConfigSection"),
            RowReader.Text(row, "SourceFile"),
            (int)RowReader.Number(row, "Line"),
            RowReader.OptionalText(row, "Problem"),
            RowReader.OptionalText(row, "TargetRepo"),
            RowReader.OptionalText(row, "TargetRoute"),
            RowReader.OptionalText(row, "TargetEvidence"),
            RowReader.OptionalText(row, "TargetConfidence")));
}
