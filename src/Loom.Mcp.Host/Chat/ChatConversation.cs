using Loom.Mcp.Host.Persistence;

namespace Loom.Mcp.Host.Chat;

/// <summary>
/// The transcript for one browser circuit. It lives outside the chat page, so moving to another menu tab and back keeps
/// the conversation, and an answer that is still streaming carries on while the user is elsewhere.
/// </summary>
public sealed partial class ChatConversation(CatalogueChatSession session, ICatalogueReader catalogue, ILogger<ChatConversation> logger) : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly List<ChatTurn> _turns = [];
    private Dictionary<string, string>? _repoNames;
    private Task _running = Task.CompletedTask;

    public event Action? Changed;

    public IReadOnlyList<ChatTurn> Turns => _turns;

    public ChatMentions Mentions { get; } = new();

    public TokenUsage Total { get; private set; } = TokenUsage.Empty;

    public bool Busy { get; private set; }

    public string Level { get; set; } = ChatLevel.Starter;

    public bool IsConfigured => session.IsConfigured;

    public void Send(string question)
    {
        if (string.IsNullOrWhiteSpace(question) || Busy || !IsConfigured)
        {
            return;
        }

        Busy = true;
        _turns.Add(new ChatTurn("user") { Text = question.Trim(), Done = true });
        var reply = new ChatTurn("assistant") { Question = question.Trim() };
        _turns.Add(reply);
        Changed?.Invoke();
        _running = AnswerAsync(question.Trim(), reply);
    }

    public void Reset()
    {
        session.Reset();
        _turns.Clear();
        Mentions.Clear();
        Total = TokenUsage.Empty;
        Changed?.Invoke();
    }

    public void NotifyChanged() => Changed?.Invoke();

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private async Task AnswerAsync(string question, ChatTurn reply)
    {
        try
        {
            await foreach (var chunk in session.AskAsync(ChatLevel.Decorate(question, Level), _cts.Token))
            {
                await ApplyAsync(reply, chunk);
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // The circuit closed mid-answer.
        }
#pragma warning disable CA1031 // The chat shows any failure (model, network, MCP) as an error turn instead of crashing the circuit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogAnswerFailed(logger, ex);
            reply.Error = $"The assistant could not answer: {ex.Message}";
        }
        finally
        {
            foreach (var open in reply.ToolCalls.Where(t => !t.Finished))
            {
                open.Finish(true);
            }

            reply.Done = true;
            Busy = false;
            Changed?.Invoke();
        }
    }

    private async Task ApplyAsync(ChatTurn reply, ChatChunk chunk)
    {
        if (chunk.ToolName is { } tool)
        {
            reply.ToolCalls.Add(new ToolCallView(chunk.ToolCallId ?? Guid.NewGuid().ToString("N"), tool, chunk.ToolArguments, chunk.ToolArgumentValues));
        }
        else if (chunk.ToolFinished)
        {
            var call = reply.ToolCalls.Find(t => t.Id == chunk.ToolCallId && !t.Finished) ?? reply.ToolCalls.Find(t => !t.Finished);
            call?.Finish(chunk.ToolFailed);
            if (call is not null && !chunk.ToolFailed)
            {
                var repos = await RepoNamesAsync();
                MentionExtractor.Collect(call.ArgumentValues, chunk.ToolResultJson, name => repos.GetValueOrDefault(name), Mentions);
            }
        }

        if (chunk.Usage is { } usage)
        {
            reply.Usage = reply.Usage.Plus(usage);
            Total = Total.Plus(usage);
        }

        if (chunk.Text is { } text)
        {
            reply.Text += text;
        }
    }

    private async Task<Dictionary<string, string>> RepoNamesAsync()
    {
        if (_repoNames is null)
        {
            var repos = await catalogue.ListReposAsync(null, null, _cts.Token);
            _repoNames = repos.ToDictionary(r => r.Name, r => r.Name, StringComparer.OrdinalIgnoreCase);
        }

        return _repoNames;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The chat answer failed")]
    private static partial void LogAnswerFailed(ILogger logger, Exception exception);
}
