namespace Loom.Mcp.Core.Extraction;

/// <summary>One thing an administrator may tune. <paramref name="Default"/> is what applies when nothing is saved, shown to the user as the built-in value.</summary>
public sealed record ExtractorOption(string Key, string Label, string Help, ExtractorOptionKind Kind = ExtractorOptionKind.Text, string Default = "");
