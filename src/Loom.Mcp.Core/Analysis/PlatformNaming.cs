namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Name prefixes your platform puts on repos, services and hosts (for example <c>acme</c> for <c>acme-billing-api</c>). They help the
/// analysis tell your own services from third-party ones, and strip the prefix when repos are grouped into systems.
/// Empty means no convention is assumed and only cluster-internal names count as yours.
/// </summary>
public sealed record PlatformNaming(IReadOnlyList<string> Prefixes)
{
    public static PlatformNaming None { get; } = new([]);

    /// <summary>Reads a list separated by semicolons, commas or spaces. Blank gives <see cref="None"/>.</summary>
    public static PlatformNaming Parse(string? list) =>
        string.IsNullOrWhiteSpace(list)
            ? None
            : new([.. list.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.ToLowerInvariant()).Distinct()]);
}
