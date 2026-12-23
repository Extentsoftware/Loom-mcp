using System.Globalization;
using Loom.Mcp.Host.Persistence.Views;
using Dapper;

namespace Loom.Mcp.Host.Persistence;

public sealed class SqliteSavedAnswerStore(SqliteConnectionFactory connections) : ISavedAnswerStore
{
    public async Task<string> SaveAsync(string question, string markdown, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO SavedAnswers (Id, Question, Markdown, CreatedAt) VALUES (@id, @question, @markdown, @createdAt)",
            new { id, question, markdown, createdAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
            cancellationToken: cancellationToken));
        return id;
    }

    public async Task<SavedAnswer?> GetAsync(string id, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.QueryFirstOrDefaultAsync<SavedAnswer>(new CommandDefinition(
            "SELECT Id, Question, Markdown, CreatedAt FROM SavedAnswers WHERE Id = @id", new { id }, cancellationToken: cancellationToken));
    }
}
