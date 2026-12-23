using System.ComponentModel;
using System.Reflection;
using System.Text;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Docs;

/// <summary>Lists every MCP tool with its arguments, read from the tool attributes so the documentation cannot drift from the code.</summary>
public static class McpToolReference
{
    public static string ToMarkdown()
    {
        var tools = typeof(McpToolReference).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(m => (Method: m, Attribute: m.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Attribute?.Name is not null)
            .OrderBy(x => x.Attribute!.Name, StringComparer.Ordinal)
            .ToList();

        var text = new StringBuilder();
        foreach (var (method, attribute) in tools)
        {
            text.Append("### `").Append(attribute!.Name).AppendLine("`").AppendLine();
            text.AppendLine(method.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty).AppendLine();
            var arguments = method.GetParameters().Where(IsArgument).ToList();
            if (arguments.Count == 0)
            {
                text.AppendLine("No arguments.").AppendLine();
                continue;
            }

            text.AppendLine("| Argument | Type | Required | Meaning |").AppendLine("| --- | --- | --- | --- |");
            foreach (var p in arguments)
            {
                var required = p.HasDefaultValue ? "no" : "yes";
                var meaning = (p.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty).Replace("|", "\\|", StringComparison.Ordinal);
                text.Append("| `").Append(p.Name).Append("` | ").Append(TypeName(p.ParameterType)).Append(" | ").Append(required).Append(" | ").Append(meaning).AppendLine(" |");
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    /// <summary>Services the host injects (the reader, stores, the cancellation token) are not arguments a client sends.</summary>
    private static bool IsArgument(ParameterInfo p) =>
        p.ParameterType != typeof(CancellationToken) && !(p.ParameterType.IsInterface || p.ParameterType.IsClass && p.ParameterType != typeof(string));

    private static string TypeName(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying == typeof(string) ? "string" : underlying == typeof(int) ? "integer" : underlying == typeof(bool) ? "boolean" : underlying.Name;
    }
}
