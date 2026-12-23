using System.Globalization;

namespace Loom.Mcp.Host.Persistence.Mapping;

/// <summary>
/// Reads columns from an untyped Dapper row. Used for queries with computed columns (MIN, COUNT, COALESCE, UNION literals):
/// SQLite cannot report a type for those when no rows come back, and Dapper's typed binding then throws.
/// </summary>
internal static class RowReader
{
    public static string Text(IDictionary<string, object?> row, string column) =>
        Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? string.Empty;

    public static string? OptionalText(IDictionary<string, object?> row, string column) =>
        row[column] is null or DBNull ? null : Convert.ToString(row[column], CultureInfo.InvariantCulture);

    public static long Number(IDictionary<string, object?> row, string column) =>
        Convert.ToInt64(row[column], CultureInfo.InvariantCulture);
}
