using System.Globalization;
using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Security;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class AccessTokenRowMappings
{
    public static AccessTokenInfo ToInfo(this AccessTokenRow row) =>
        new(row.Id, row.Owner, row.Name, row.Prefix, Parse(row.CreatedUtc), Parse(row.ExpiresUtc), ParseOrNull(row.LastUsedUtc), ParseOrNull(row.RevokedUtc));

    private static DateTimeOffset Parse(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static DateTimeOffset? ParseOrNull(string? value) => string.IsNullOrEmpty(value) ? null : Parse(value);
}
