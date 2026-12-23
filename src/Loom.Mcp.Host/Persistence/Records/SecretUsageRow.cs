namespace Loom.Mcp.Host.Persistence.Records;

internal sealed record SecretUsageRow(string Repo, string Name, string Kinds, string Confidence, string? Vault, long FileCount, string ExampleFile)
{
    public const string Columns = """
        Repo, MIN(Name) AS Name, GROUP_CONCAT(DISTINCT Kind) AS Kinds, MIN(Confidence) AS Confidence,
        MAX(Vault) AS Vault, COUNT(DISTINCT SourceFile) AS FileCount, MIN(SourceFile) AS ExampleFile
        """;
}
