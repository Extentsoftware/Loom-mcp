using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Loom.Mcp.Host.Docs;

/// <summary>The About and MCP documentation pages, written as Markdown and embedded in the assembly.</summary>
public static class DocumentLibrary
{
    public static string Read(string name)
    {
        var assembly = typeof(DocumentLibrary).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith($".{name}", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>The MCP documentation with the server's address filled in and the tool reference generated from the code.</summary>
    public static string McpDocs(string baseUri)
    {
        var root = baseUri.TrimEnd('/');
        var mcpUrl = root + "/mcp";
        return Read("McpDocs.md")
            .Replace("{MCP_URL}", mcpUrl, StringComparison.Ordinal)
            .Replace("{CURSOR_INSTALL_URL}", CursorInstallUrl(mcpUrl), StringComparison.Ordinal)
            .Replace("{HEALTH_URL}", root + "/health", StringComparison.Ordinal)
            .Replace("{TOOL_REFERENCE}", McpToolReference.ToMarkdown(), StringComparison.Ordinal);
    }

    private static string CursorInstallUrl(string mcpUrl)
    {
        var config = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { url = mcpUrl })));
        return $"https://cursor.com/en/install-mcp?name=loom&config={Uri.EscapeDataString(config)}";
    }
}
