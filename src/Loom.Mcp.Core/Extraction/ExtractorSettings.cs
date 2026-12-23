using System.Globalization;

namespace Loom.Mcp.Core.Extraction;

/// <summary>The saved values of one plugin's options. Anything not saved reads as its default, so a plugin behaves as it always did until someone changes it.</summary>
public sealed class ExtractorSettings
{
    public static ExtractorSettings Empty { get; } = new(new Dictionary<string, string>());

    private readonly IReadOnlyDictionary<string, string> _values;

    public ExtractorSettings(IReadOnlyDictionary<string, string> values) => _values = values;

    public string Text(string key, string fallback = "") =>
        _values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : fallback;

    public int Number(string key, int fallback) =>
        int.TryParse(Text(key), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    public IReadOnlyList<string> Lines(string key) =>
        [.. Text(key).Split(['\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
