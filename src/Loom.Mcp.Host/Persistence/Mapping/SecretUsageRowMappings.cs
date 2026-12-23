using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class SecretUsageRowMappings
{
    public static SecretUsageRow ToSecretUsageRow(this IDictionary<string, object?> row) => new(
        RowReader.Text(row, nameof(SecretUsageRow.Repo)),
        RowReader.Text(row, nameof(SecretUsageRow.Name)),
        RowReader.Text(row, nameof(SecretUsageRow.Kinds)),
        RowReader.Text(row, nameof(SecretUsageRow.Confidence)),
        RowReader.OptionalText(row, nameof(SecretUsageRow.Vault)),
        RowReader.Number(row, nameof(SecretUsageRow.FileCount)),
        RowReader.Text(row, nameof(SecretUsageRow.ExampleFile)));

    public static SecretUsageHit ToHit(this SecretUsageRow row) =>
        new(row.Repo, row.Name, row.Kinds, row.Confidence, row.Vault, checked((int)row.FileCount), row.ExampleFile);
}
