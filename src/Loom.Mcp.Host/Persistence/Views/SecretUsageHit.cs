namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>One repo's use of one Key Vault secret name, collapsed across files. Kinds lists how it was found (code, setting, reference, pipeline, helm); Confidence is certain, probable or pattern. Values are never stored.</summary>
public sealed record SecretUsageHit(string Repo, string Name, string Kinds, string Confidence, string? Vault, int FileCount, string ExampleFile);
