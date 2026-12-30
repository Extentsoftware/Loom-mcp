using System.Globalization;
using System.Text.Json;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Persistence.Mapping;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Host.Persistence;

public sealed class SqliteCatalogueWriter(SqliteConnectionFactory connections) : ICatalogueWriter
{
    private const string ClearAll = """
        DELETE FROM Repos WHERE 1 = 1;
        DELETE FROM Hosting WHERE 1 = 1;
        DELETE FROM DeploymentUnits WHERE 1 = 1;
        DELETE FROM UnitLinks WHERE 1 = 1;
        DELETE FROM Endpoints WHERE 1 = 1;
        DELETE FROM ClientCalls WHERE 1 = 1;
        DELETE FROM DbAccess WHERE 1 = 1;
        DELETE FROM BusLinks WHERE 1 = 1;
        DELETE FROM MessageFields WHERE 1 = 1;
        DELETE FROM ServiceLinks WHERE 1 = 1;
        DELETE FROM RepoMeta WHERE 1 = 1;
        DELETE FROM SecretRefs WHERE 1 = 1;
        DELETE FROM Packages WHERE 1 = 1;
        DELETE FROM Contributors WHERE 1 = 1;
        DELETE FROM CommitHistory WHERE 1 = 1;
        DELETE FROM CommitTickets WHERE 1 = 1;
        """;

    public async Task SaveAsync(ScanResult result, DateTimeOffset startedAt, DateTimeOffset finishedAt, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        var before = await ChangeDetector.FromDatabaseAsync(connection, transaction, cancellationToken);
        var changes = ChangeDetector.Diff(before, ChangeDetector.FromScan(result), finishedAt.ToString("O", CultureInfo.InvariantCulture));
        await connection.ExecuteAsync(new CommandDefinition(ClearAll, transaction: transaction, cancellationToken: cancellationToken));
        await InsertReposAsync(connection, transaction, result, cancellationToken);
        await InsertScanAsync(connection, transaction, result, startedAt, finishedAt, cancellationToken);
        await Run(connection, transaction,
            "INSERT INTO Changes (At, Repo, Kind, ChangeType, Detail) VALUES (@At, @Repo, @Kind, @ChangeType, @Detail)", changes, cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM Changes WHERE At < @cutoff", new { cutoff = finishedAt.AddDays(-90).ToString("O", CultureInfo.InvariantCulture) }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task InsertReposAsync(SqliteConnection connection, SqliteTransaction transaction, ScanResult result, CancellationToken ct)
    {
        await Run(connection, transaction,
            "INSERT INTO Repos (Name, Url, Branch, ReadmeSummary, ReadmeText, SourceId, ShortName) VALUES (@Name, @Url, @Branch, @ReadmeSummary, @ReadmeText, @SourceId, @ShortName)",
            result.Repos.Select(r => new { r.Name, r.Url, r.Branch, r.ReadmeSummary, r.ReadmeText, r.SourceId, r.ShortName }), ct);
        await Run(connection, transaction,
            "INSERT INTO RepoMeta (Repo, Kind, Value, SourceFile) VALUES (@Repo, @Kind, @Value, @SourceFile)",
            result.Repos.SelectMany(r => r.Meta.Select(m => new { Repo = r.Name, m.Kind, m.Value, m.SourceFile })), ct);
        await Run(connection, transaction,
            "INSERT INTO Contributors (Repo, Name, Commits, RecentCommits, LastCommit, Rank) VALUES (@Repo, @Name, @Commits, @RecentCommits, @LastCommit, @Rank)",
            result.Repos.SelectMany(r => r.Contributors.Select((c, rank) => new { Repo = r.Name, c.Name, c.Commits, c.RecentCommits, LastCommit = c.LastCommit.ToString("O", CultureInfo.InvariantCulture), Rank = rank })), ct);
        await Run(connection, transaction,
            "INSERT INTO CommitHistory (Repo, Sha, At, Author, Subject) VALUES (@Repo, @Sha, @At, @Author, @Subject)",
            result.Repos.SelectMany(r => r.History.Select(h => new { Repo = r.Name, h.Sha, At = h.At.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), h.Author, h.Subject })), ct);
        await Run(connection, transaction,
            "INSERT INTO CommitTickets (Repo, Sha, Ticket) VALUES (@Repo, @Sha, @Ticket)",
            result.Repos.SelectMany(r => r.History.SelectMany(h => h.Tickets.Select(t => new { Repo = r.Name, h.Sha, Ticket = t }))), ct);
        await Run(connection, transaction,
            "INSERT INTO Hosting (Repo, Kind, Evidence) VALUES (@Repo, @Kind, @Evidence)",
            result.Repos.SelectMany(r => r.Hosting.Select(h => new { Repo = r.Name, h.Kind, h.Evidence })), ct);
        await Run(connection, transaction,
            "INSERT INTO DeploymentUnits (Repo, Name, Platform, Workload, Root, Evidence, ProjectRoots) VALUES (@Repo, @Name, @Platform, @Workload, @Root, @Evidence, @ProjectRoots)",
            result.Repos.SelectMany(r => r.Units.Select(u => new { Repo = r.Name, u.Name, u.Platform, u.Workload, u.Root, u.Evidence, ProjectRoots = u.JoinRoots() })), ct);
        await Run(connection, transaction,
            "INSERT INTO UnitLinks (Repo, FromUnit, ToUnit, Protocol, Detail, SourceFile) VALUES (@Repo, @From, @To, @Protocol, @Detail, @SourceFile)",
            result.Repos.SelectMany(r => r.UnitLinks.Select(l => new { Repo = r.Name, l.From, l.To, l.Protocol, l.Detail, l.SourceFile })), ct);
        await Run(connection, transaction,
            "INSERT INTO Endpoints (Repo, Visibility, Method, Route, SourceFile, Line) VALUES (@Repo, @Visibility, @Method, @Route, @SourceFile, @Line)",
            result.Repos.SelectMany(r => r.Endpoints.Select(e => new { Repo = r.Name, e.Visibility, e.Method, e.Route, e.SourceFile, e.Line })), ct);
        await Run(connection, transaction,
            "INSERT INTO ClientCalls (Repo, ClientType, Method, Route, ConfigSection, SourceFile, Line, Problem, TargetRepo, TargetRoute, TargetEvidence, TargetConfidence) VALUES (@Repo, @ClientType, @Method, @Route, @ConfigSection, @SourceFile, @Line, @Problem, @TargetRepo, @TargetRoute, @TargetEvidence, @TargetConfidence)",
            result.Repos.SelectMany(r => r.ClientCalls.Select(c => new { Repo = r.Name, c.ClientType, c.Method, c.Route, c.ConfigSection, c.SourceFile, c.Line, c.Problem, c.TargetRepo, c.TargetRoute, c.TargetEvidence, c.TargetConfidence })), ct);
        await Run(connection, transaction,
            "INSERT INTO DbAccess (Repo, ObjectType, ObjectName, Operation, SourceFile) VALUES (@Repo, @ObjectType, @ObjectName, @Operation, @SourceFile)",
            result.Repos.SelectMany(r => r.DbAccess.Select(d => new { Repo = r.Name, d.ObjectType, d.ObjectName, d.Operation, d.SourceFile })), ct);
        await Run(connection, transaction,
            "INSERT INTO BusLinks (Repo, Direction, Topic, Subscription, MessageType, SourceFile) VALUES (@Repo, @Direction, @Topic, @Subscription, @MessageType, @SourceFile)",
            result.Repos.SelectMany(r => r.BusLinks.Select(b => new { Repo = r.Name, b.Direction, b.Topic, b.Subscription, b.MessageType, b.SourceFile })), ct);
        await Run(connection, transaction,
            "INSERT INTO MessageFields (Repo, MessageType, Field, FieldType, Required, SourceFile, Line) VALUES (@Repo, @MessageType, @Field, @FieldType, @Required, @SourceFile, @Line)",
            result.Repos.SelectMany(r => r.MessageFields.Select(f => new { Repo = r.Name, f.MessageType, f.Field, f.FieldType, f.Required, f.SourceFile, f.Line })), ct);
        await Run(connection, transaction,
            "INSERT INTO ServiceLinks (Repo, ConfigKey, Url, TargetRepo, SourceFile, Line, ResolvedBy, Candidates) VALUES (@Repo, @ConfigKey, @Url, @TargetRepo, @SourceFile, @Line, @ResolvedBy, @Candidates)",
            result.Repos.SelectMany(r => r.ServiceLinks.Select(s => new { Repo = r.Name, s.ConfigKey, s.Url, s.TargetRepo, s.SourceFile, s.Line, s.ResolvedBy, s.Candidates })), ct);
        await Run(connection, transaction,
            "INSERT INTO Packages (Repo, Direction, Name, Version, SourceFile, Ecosystem) VALUES (@Repo, @Direction, @Name, @Version, @SourceFile, @Ecosystem)",
            result.Repos.SelectMany(r => r.Packages.Select(x => new { Repo = r.Name, x.Direction, x.Name, x.Version, x.SourceFile, x.Ecosystem })), ct);
        await Run(connection, transaction,
            "INSERT INTO SecretRefs (Repo, Name, Kind, Confidence, Vault, SourceFile) VALUES (@Repo, @Name, @Kind, @Confidence, @Vault, @SourceFile)",
            result.Repos.SelectMany(r => r.SecretRefs.Select(x => new { Repo = r.Name, x.Name, x.Kind, x.Confidence, x.Vault, x.SourceFile })), ct);
    }

    private static Task<int> InsertScanAsync(SqliteConnection connection, SqliteTransaction transaction, ScanResult result,
        DateTimeOffset startedAt, DateTimeOffset finishedAt, CancellationToken ct) =>
        Run(connection, transaction,
            "INSERT INTO Scans (StartedAt, FinishedAt, RepoCount, FailureCount, Failures) VALUES (@StartedAt, @FinishedAt, @RepoCount, @FailureCount, @Failures)",
            [new
            {
                StartedAt = startedAt.ToString("O", CultureInfo.InvariantCulture),
                FinishedAt = finishedAt.ToString("O", CultureInfo.InvariantCulture),
                RepoCount = result.Repos.Count,
                FailureCount = result.Failures.Count,
                Failures = JsonSerializer.Serialize(result.Failures),
            }],
            ct);

    private static Task<int> Run<T>(SqliteConnection connection, SqliteTransaction transaction, string sql, IEnumerable<T> rows, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(sql, rows.ToList(), transaction, cancellationToken: ct));
}
