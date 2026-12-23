using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence;

public interface ISavedAnswerStore
{
    Task<string> SaveAsync(string question, string markdown, CancellationToken cancellationToken);

    Task<SavedAnswer?> GetAsync(string id, CancellationToken cancellationToken);
}
