using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class SearchHitMappings
{
    public static SearchHit ToSearchHit(this IDictionary<string, object?> row) => new(
        RowReader.Text(row, nameof(SearchHit.Kind)),
        RowReader.Text(row, nameof(SearchHit.Repo)),
        RowReader.Text(row, nameof(SearchHit.Detail)));
}
