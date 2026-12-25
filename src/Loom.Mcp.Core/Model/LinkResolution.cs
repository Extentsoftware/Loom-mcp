namespace Loom.Mcp.Core.Model;

/// <summary>How a link between two repos was worked out, and how far that can be trusted.</summary>
public static class LinkResolution
{
    public const string ServiceName = "service-name";
    public const string GatewayPath = "gateway-path";
    public const string HostName = "host-name";
    public const string SectionName = "section-name";

    /// <summary>Several charts had the service name; the one nearest the caller was taken.</summary>
    public const string NearestServiceName = "nearest-service-name";

    public const string Certain = "certain";
    public const string Probable = "probable";

    /// <summary>Only a URL that names a chart's own service is proof; the rest match on how things are named. Null when unknown.</summary>
    public static string? ConfidenceOf(string? resolvedBy) => resolvedBy switch
    {
        null => null,
        ServiceName => Certain,
        _ => Probable,
    };

    /// <summary>A relationship read from C# (with comments removed) is certain; one only named in configuration or script is probable.</summary>
    public static string? ConfidenceOfFile(string? sourceFile) =>
        sourceFile is null ? null : sourceFile.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? Certain : Probable;

    /// <summary>A chain is only as sure as its weakest part.</summary>
    public static string? Weakest(string? first, string? second) => first == Probable || second == Probable ? Probable : first ?? second;

    public static string? Evidence(string? sourceFile, int line, string? resolvedBy)
    {
        if (sourceFile is null)
        {
            return null;
        }

        var place = line > 0 ? $"{sourceFile}:{line}" : sourceFile;
        return resolvedBy is null ? place : $"{place} (matched by {resolvedBy.Replace('-', ' ')})";
    }
}
