using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class ScanStatusRowMappings
{
    public static ScanStatus ToStatus(this ScanStatusRow row) =>
        new(row.StartedAt, row.FinishedAt, checked((int)row.RepoCount), checked((int)row.FailureCount), row.Failures);
}
