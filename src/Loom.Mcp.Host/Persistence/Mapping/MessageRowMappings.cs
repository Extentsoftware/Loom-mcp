using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class MessageRowMappings
{
    public static EstateMessageField ToEstateMessageField(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "Repo"),
            new MessageFieldFact(
                RowReader.Text(row, "MessageType"),
                RowReader.Text(row, "Field"),
                RowReader.Text(row, "FieldType"),
                RowReader.Number(row, "Required") == 1,
                RowReader.Text(row, "SourceFile"),
                (int)RowReader.Number(row, "Line")));
}
