using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

/// <summary>
/// Rejects a tool call that names an argument the tool does not have. The SDK drops such arguments silently, so a
/// call like <c>find_database_usage(table: "X")</c> would run with no filter and return an unrelated list that looks valid.
/// </summary>
public static class UnknownArgumentGuard
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        (context, cancellationToken) =>
        {
            var error = Check(context.Server.ServerOptions.ToolCollection, context.Params);
            return error is null ? next(context, cancellationToken) : ValueTask.FromResult(error);
        };

    public static CallToolResult? Check(McpServerPrimitiveCollection<McpServerTool>? tools, CallToolRequestParams? call)
    {
        if (call?.Arguments is not { Count: > 0 } arguments || tools is null || !tools.TryGetPrimitive(call.Name, out var tool))
        {
            return null;
        }

        var known = KnownArguments(tool.ProtocolTool.InputSchema);
        var unknown = arguments.Keys.Where(k => !known.Contains(k)).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count == 0)
        {
            return null;
        }

        var message = $"Unknown argument(s) for {call.Name}: {string.Join(", ", unknown)}. Valid arguments: {string.Join(", ", known.Order(StringComparer.Ordinal))}. Nothing was run.";
        return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = message }] };
    }

    private static HashSet<string> KnownArguments(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object
            ? properties.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal)
            : [];
}
