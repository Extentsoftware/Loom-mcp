using System.Text;

namespace Loom.Mcp.Host.Rendering;

/// <summary>Builds a Mermaid flowchart. Nodes get short ids and quoted labels so repo names with dots and dashes render.</summary>
internal sealed class MermaidGraph
{
    private readonly Dictionary<string, string> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _lines = [];
    private readonly HashSet<string> _edges = new(StringComparer.Ordinal);
    private int _groups;

    public string Node(string label, string? cssClass = null, bool cylinder = false)
    {
        if (_nodes.TryGetValue(label, out var existing))
        {
            return existing;
        }

        var id = "n" + _nodes.Count;
        _nodes[label] = id;
        _lines.Add(cylinder ? $"  {id}[(\"{Escape(label)}\")]" : $"  {id}[\"{Escape(label)}\"]");
        if (cssClass is not null)
        {
            _lines.Add($"  class {id} {cssClass}");
        }

        return id;
    }

    public void Edge(string from, string to, string? label = null, bool dotted = false)
    {
        var arrow = dotted ? "-.->" : "-->";
        var text = label is null ? $"  {from} {arrow} {to}" : $"  {from} {arrow}|\"{Escape(label)}\"| {to}";
        if (_edges.Add(text))
        {
            _lines.Add(text);
        }
    }

    public void BeginGroup(string label)
    {
        _groups++;
        _lines.Add($"  subgraph g{_groups}[\"{Escape(label)}\"]");
    }

    public void EndGroup() => _lines.Add("  end");

    public string LastGroupId => $"g{_groups}";

    public int NodeCount => _nodes.Count;

    public override string ToString()
    {
        var sb = new StringBuilder("flowchart LR\n");
        foreach (var line in _lines)
        {
            sb.Append(line).Append('\n');
        }

        sb.Append("  classDef focus fill:#1e6fd9,stroke:#0b3d91,color:#fff\n");
        sb.Append("  classDef topic fill:#fff4d6,stroke:#c79100\n");
        sb.Append("  classDef kubernetes fill:#e1ecfb,stroke:#1e6fd9\n");
        sb.Append("  classDef aci fill:#fde7d3,stroke:#d9731e\n");
        sb.Append("  classDef function fill:#dff5e1,stroke:#2e9d4a\n");
        sb.Append("  classDef container fill:#eceff3,stroke:#7a8696\n");
        sb.Append("  classDef firmware fill:#e3f6f5,stroke:#14878a\n");
        sb.Append("  classDef store fill:#f3e8fd,stroke:#8a4fbf\n");
        return sb.ToString();
    }

    // A newline in a label becomes a line break; everything else that Mermaid would read as markup is escaped.
    private static string Escape(string text) =>
        string.Join("<br/>", text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n').Select(EscapeLine));

    private static string EscapeLine(string line) =>
        line.Replace("\"", "#quot;", StringComparison.Ordinal)
            .Replace("<", "#lt;", StringComparison.Ordinal)
            .Replace(">", "#gt;", StringComparison.Ordinal);
}
