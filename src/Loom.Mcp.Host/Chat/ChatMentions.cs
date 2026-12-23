namespace Loom.Mcp.Host.Chat;

/// <summary>A database object, index or container the conversation has looked at.</summary>
public sealed record MentionedDbObject(string ObjectType, string ObjectName);

/// <summary>Everything the tool calls have surfaced so far in a conversation, for the "Explored" tab.</summary>
public sealed class ChatMentions
{
    private readonly SortedSet<string> _repos = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedSet<string> _topics = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MentionedDbObject> _db = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> Repos => _repos;

    public IReadOnlyCollection<string> Topics => _topics;

    public IReadOnlyList<MentionedDbObject> DbObjects => [.. _db.Values.OrderBy(d => d.ObjectName, StringComparer.OrdinalIgnoreCase)];

    public int Count => _repos.Count + _topics.Count + _db.Count;

    public void AddRepo(string repo) => _repos.Add(repo);

    public void AddTopic(string topic) => _topics.Add(topic);

    public void AddDb(MentionedDbObject item) => _db.TryAdd($"{item.ObjectType}|{item.ObjectName}", item);

    public void Clear()
    {
        _repos.Clear();
        _topics.Clear();
        _db.Clear();
    }
}
