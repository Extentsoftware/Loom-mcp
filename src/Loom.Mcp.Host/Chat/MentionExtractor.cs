using System.Text.Json;

namespace Loom.Mcp.Host.Chat;

/// <summary>
/// Pulls the repos, database objects and Service Bus topics out of a tool call's arguments and JSON result.
/// A repo is only kept when it is a name the catalogue knows, so nothing is guessed from free text.
/// </summary>
public static class MentionExtractor
{
    private const int MaxDepth = 8;

    private static readonly string[] RepoKeys = ["repo", "targetRepo", "name"];

    public static void Collect(IReadOnlyDictionary<string, string?>? arguments, string? resultJson, Func<string, string?> knownRepo, ChatMentions into)
    {
        if (arguments is not null)
        {
            foreach (var pair in arguments.Where(a => RepoKeys.Contains(a.Key, StringComparer.OrdinalIgnoreCase) && a.Value is not null))
            {
                AddRepo(pair.Value!, knownRepo, into);
            }
        }

        if (!string.IsNullOrWhiteSpace(resultJson))
        {
            Walk(resultJson, 0, knownRepo, into);
        }
    }

    private static void Walk(string json, int depth, Func<string, string?> knownRepo, ChatMentions into)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            Visit(document.RootElement, depth, knownRepo, into);
        }
        catch (JsonException)
        {
            // Plain text result: nothing to extract.
        }
    }

    private static void Visit(JsonElement element, int depth, Func<string, string?> knownRepo, ChatMentions into)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                VisitObject(element, depth, knownRepo, into);
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Visit(item, depth + 1, knownRepo, into);
                }

                break;
            case JsonValueKind.String:
                // MCP results wrap the tool's JSON inside a text string.
                var text = element.GetString();
                if (text is not null && text.Length > 1 && (text[0] == '{' || text[0] == '['))
                {
                    Walk(text, depth + 1, knownRepo, into);
                }

                break;
            default:
                break;
        }
    }

    private static void VisitObject(JsonElement element, int depth, Func<string, string?> knownRepo, ChatMentions into)
    {
        string? type = null;
        string? objectName = null;
        foreach (var property in element.EnumerateObject())
        {
            var key = property.Name;
            if (property.Value.ValueKind == JsonValueKind.String)
            {
                var value = property.Value.GetString();
                if (value is null)
                {
                    continue;
                }

                if (RepoKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                {
                    AddRepo(value, knownRepo, into);
                }
                else if (key.Equals("topic", StringComparison.OrdinalIgnoreCase))
                {
                    into.AddTopic(value);
                }
                else if (key.Equals("objectType", StringComparison.OrdinalIgnoreCase))
                {
                    type = value;
                }
                else if (key.Equals("objectName", StringComparison.OrdinalIgnoreCase))
                {
                    objectName = value;
                }
                else
                {
                    Visit(property.Value, depth + 1, knownRepo, into);
                }
            }
            else if (key.Equals("topics", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var topic in property.Value.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String))
                {
                    into.AddTopic(topic.GetString()!);
                }
            }
            else
            {
                Visit(property.Value, depth + 1, knownRepo, into);
            }
        }

        if (type is not null && objectName is { Length: > 0 } && !objectName.StartsWith('('))
        {
            into.AddDb(new MentionedDbObject(type, objectName));
        }
    }

    private static void AddRepo(string candidate, Func<string, string?> knownRepo, ChatMentions into)
    {
        if (knownRepo(candidate) is { } repo)
        {
            into.AddRepo(repo);
        }
    }
}
