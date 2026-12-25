using System.Globalization;
using System.Text.RegularExpressions;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Compares the path a client asks for with the route an endpoint declares. A parameter is written <c>{}</c> on both sides.</summary>
public static partial class RouteTemplate
{
    public const string Parameter = "{}";

    public static string[] Segments(string route)
    {
        // The "?" of an optional parameter, {id?}, does not start a query.
        var query = QueryRegex().Match(route);
        var path = query.Success ? route[..query.Index] : route;
        return [.. path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Segment)];
    }

    // A parameter keeps the type its constraint demands, so that a fixed word cannot pass for a number or an id.
    private static string Segment(string segment)
    {
        if (!segment.Contains('{', StringComparison.Ordinal))
        {
            return segment.ToLowerInvariant();
        }

        var constraint = ConstraintRegex().Match(segment);
        return constraint.Success ? $"{{{constraint.Groups[1].Value.ToLowerInvariant()}}}" : Parameter;
    }

    private static bool Accepts(string parameter, string value) => value == Parameter || parameter switch
    {
        "{int}" or "{long}" => long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
        "{guid}" => Guid.TryParse(value, out _),
        "{bool}" => bool.TryParse(value, out _),
        _ => true,
    };

    /// <summary>
    /// How many literal parts agree, or null when the two cannot be the same request. An endpoint parameter accepts any value;
    /// a value the client only knows at run time fits only a parameter, never a fixed word.
    /// </summary>
    public static int? Score(IReadOnlyList<string> client, IReadOnlyList<string> endpoint)
    {
        if (client.Count != endpoint.Count)
        {
            return null;
        }

        var literals = 0;
        for (var i = 0; i < client.Count; i++)
        {
            if (endpoint[i].StartsWith('{'))
            {
                if (!Accepts(endpoint[i], client[i]))
                {
                    return null;
                }

                continue;
            }

            if (client[i] != endpoint[i])
            {
                return null;
            }

            literals++;
        }

        return literals;
    }

    [GeneratedRegex(@"\?(?!\})")]
    private static partial Regex QueryRegex();

    [GeneratedRegex(@":(int|long|guid|bool)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ConstraintRegex();
}
