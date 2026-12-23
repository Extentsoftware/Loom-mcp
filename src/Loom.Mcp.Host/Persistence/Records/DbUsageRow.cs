namespace Loom.Mcp.Host.Persistence.Records;

internal sealed record DbUsageRow(string Repo, string ObjectType, string ObjectName, string Operation, long FileCount, string ExampleFile)
{
    public const string Columns = """
        Repo, ObjectType, MIN(ObjectName) AS ObjectName, Operation,
        COUNT(DISTINCT SourceFile) AS FileCount, MIN(SourceFile) AS ExampleFile
        """;
}
