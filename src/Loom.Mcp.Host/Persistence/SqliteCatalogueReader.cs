using System.Globalization;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Mapping;
using Loom.Mcp.Host.Persistence.Records;
using Loom.Mcp.Host.Persistence.Views;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Host.Persistence;

public sealed class SqliteCatalogueReader(SqliteConnectionFactory connections, PlatformNaming? naming = null, Func<ContributorAliases>? aliases = null) : ICatalogueReader
{
    private const string LikeEscape = "ESCAPE '\\'";

    public async Task<IReadOnlyList<RepoSummary>> ListReposAsync(string? text, string? hosting, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT {RepoSummaryRow.Columns} FROM Repos r
            WHERE (@like IS NULL OR r.Name LIKE @like {LikeEscape} OR r.ReadmeSummary LIKE @like {LikeEscape} OR r.ReadmeText LIKE @like {LikeEscape})
              AND (@hosting IS NULL OR EXISTS (SELECT 1 FROM Hosting h WHERE h.Repo = r.Name AND h.Kind = @hosting))
            ORDER BY r.Name
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, sql, new { like = Like(text), hosting }, cancellationToken);
        return [.. rows.Select(r => r.ToRepoSummaryRow().ToSummary())];
    }

    public Task<RepoDetail?> GetRepoAsync(string name, CancellationToken cancellationToken) => GetRepoAsync(name, null, cancellationToken);

    public async Task<RepoDetail?> GetRepoAsync(string name, string? unit, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, $"SELECT {RepoSummaryRow.Columns} FROM Repos r WHERE r.Name = @name", new { name }, cancellationToken);
        if (rows.Count == 0)
        {
            return null;
        }

        var p = new { name };
        var unitRows = await QueryRows(connection, "SELECT Name, Platform, Workload, Root, Evidence, ProjectRoots FROM DeploymentUnits WHERE Repo = @name ORDER BY Root, Name", p, cancellationToken);
        var units = unitRows.Select(r => r.ToUnitFact()).ToList();
        var endpoints = (await QueryRows(connection, "SELECT Visibility, Method, Route, SourceFile, Line FROM Endpoints WHERE Repo = @name ORDER BY Route, Method", p, cancellationToken))
            .Select(r => r.ToEndpointFact())
            .ToList();
        var busLinks = await Query<BusLinkFact>(connection, "SELECT Direction, Topic, Subscription, MessageType, SourceFile FROM BusLinks WHERE Repo = @name ORDER BY Direction, Topic, MessageType", p, cancellationToken);
        var serviceLinks = (await QueryRows(connection, "SELECT ConfigKey, Url, TargetRepo, SourceFile, Line, ResolvedBy, Candidates FROM ServiceLinks WHERE Repo = @name ORDER BY ConfigKey", p, cancellationToken))
            .Select(r => r.ToServiceLinkFact())
            .ToList();
        var dbRows = (await QueryRows(connection, "SELECT ObjectType, ObjectName, Operation, SourceFile FROM DbAccess WHERE Repo = @name", p, cancellationToken))
            .Select(r => new DbAccessFact(RowReader.Text(r, "ObjectType"), RowReader.Text(r, "ObjectName"), RowReader.Text(r, "Operation"), RowReader.Text(r, "SourceFile")))
            .ToList();

        var unitLinks = await Query<UnitLinkFact>(connection, "SELECT FromUnit AS [From], ToUnit AS [To], Protocol, Detail, SourceFile FROM UnitLinks WHERE Repo = @name ORDER BY FromUnit, ToUnit, Protocol", p, cancellationToken);
        var views = DeploymentUnitMappings.ToViews(units, endpoints, dbRows, busLinks);
        var hosting = await Query<HostingFact>(connection, "SELECT Kind, Evidence FROM Hosting WHERE Repo = @name ORDER BY Kind, Evidence", p, cancellationToken);
        var summary = rows[0].ToRepoSummaryRow().ToSummary();
        var whole = new RepoDetail(summary, hosting, views, endpoints, DeploymentUnitMappings.CollapseDb(dbRows, units), busLinks, serviceLinks, UnitLinks: unitLinks);
        if (string.IsNullOrWhiteSpace(unit))
        {
            return await WithExtrasAsync(connection, whole, whole, cancellationToken);
        }

        var selected = units.FirstOrDefault(u => u.Name.Equals(unit, StringComparison.OrdinalIgnoreCase));
        if (selected is null)
        {
            return null;
        }

        bool Owns(string file) => UnitAttribution.UnitsFor([selected], file).Count > 0;
        var filtered = new RepoDetail(
            summary,
            hosting,
            [.. views.Where(v => v.Unit == selected)],
            [.. endpoints.Where(e => Owns(e.SourceFile))],
            DeploymentUnitMappings.CollapseDb(dbRows.Where(d => Owns(d.SourceFile)), [selected]),
            [.. busLinks.Where(b => Owns(b.SourceFile))],
            [.. serviceLinks.Where(s => Owns(s.SourceFile))],
            UnitLinks: [.. unitLinks.Where(l => l.From == selected.Name || l.To == selected.Name)]);
        return await WithExtrasAsync(connection, filtered, whole, cancellationToken);
    }

    public async Task<IReadOnlyList<EndpointHit>> FindEndpointsAsync(string? text, string? visibility, string? repo, int limit, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT Repo, Visibility, Method, Route, SourceFile FROM Endpoints
            WHERE (@like IS NULL OR Route LIKE @like {LikeEscape})
              AND (@visibility IS NULL OR Visibility = @visibility)
              AND (@repo IS NULL OR Repo = @repo)
            ORDER BY Repo, Route, Method LIMIT @limit
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await Query<EndpointHit>(connection, sql, new { like = Like(text), visibility, repo, limit }, cancellationToken);
    }

    public async Task<IReadOnlyList<SecretUsageHit>> FindSecretUsageAsync(string? text, string? repo, int limit, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT {SecretUsageRow.Columns} FROM SecretRefs
            WHERE (@like IS NULL OR Name LIKE @like {LikeEscape})
              AND (@repo IS NULL OR Repo = @repo)
            GROUP BY Repo, Name
            ORDER BY Name, Repo LIMIT @limit
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, sql, new { like = Like(text), repo, limit }, cancellationToken);
        return [.. rows.Select(r => r.ToSecretUsageRow().ToHit())];
    }

    public async Task<IReadOnlyList<DbUsageHit>> FindDbUsageAsync(string? text, string? repo, int limit, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT {DbUsageRow.Columns} FROM DbAccess
            WHERE (@like IS NULL OR ObjectName LIKE @like {LikeEscape})
              AND (@repo IS NULL OR Repo = @repo)
            GROUP BY Repo, ObjectType, ObjectName, Operation
            ORDER BY ObjectName, Repo, Operation LIMIT @limit
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, sql, new { like = Like(text), repo, limit }, cancellationToken);
        return [.. rows.Select(r => r.ToDbUsageRow().ToHit())];
    }

    public async Task<IReadOnlyList<EstatePackage>> GetPackagesAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await PackagesAsync(connection, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetContributorNamesAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, "SELECT DISTINCT Name FROM Contributors ORDER BY Name COLLATE NOCASE", null, cancellationToken);
        return [.. rows.Select(r => RowReader.Text(r, "Name")).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<IReadOnlyList<HistoryEntry>> GetHistoryAsync(string? repo, string? ticket, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        // Only the filters asked for go in: an "@x IS NULL OR" test stops SQLite using an index.
        var filters = new List<string>();
        if (repo is not null)
        {
            filters.Add("h.Repo = @repo");
        }

        if (ticket is not null)
        {
            filters.Add("t.Ticket = @ticket");
        }

        if (since is not null)
        {
            filters.Add("h.At >= @since");
        }

        var sql = $"""
            SELECT h.Repo AS Repo, h.Sha AS Sha, h.At AS At, h.Author AS Author, h.Subject AS Subject, t.Ticket AS Ticket
            FROM CommitHistory h {(ticket is null ? "LEFT JOIN" : "JOIN")} CommitTickets t ON t.Repo = h.Repo AND t.Sha = h.Sha
            {(filters.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", filters))}
            ORDER BY h.At DESC, h.Repo, h.Sha, t.Ticket
            """;
        var rows = await QueryRows(connection, sql, new { repo, ticket, since = Stamp(since) }, cancellationToken);
        var people = Aliases;
        return [.. rows.Select(r => r.ToHistoryEntry(people))];
    }

    private static string? Stamp(DateTimeOffset? at) => at?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTicketReposAsync(string repo, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var dated = since is null
            ? string.Empty
            : "AND EXISTS (SELECT 1 FROM CommitHistory h WHERE h.Repo = c.Repo AND h.Sha = c.Sha AND h.At >= @since)";
        var rows = await QueryRows(connection,
            $"SELECT DISTINCT c.Ticket AS Ticket, c.Repo AS Repo FROM CommitTickets c WHERE c.Ticket IN (SELECT Ticket FROM CommitTickets WHERE Repo = @repo) {dated} ORDER BY c.Repo COLLATE NOCASE",
            new { repo, since = Stamp(since) }, cancellationToken);
        return rows.GroupBy(r => RowReader.Text(r, "Ticket"), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(r => RowReader.Text(r, "Repo"))], StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlySet<string>> GetReposWithPartialHistoryAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, "SELECT DISTINCT Repo FROM RepoMeta WHERE Kind = 'history'", null, cancellationToken);
        return rows.Select(r => RowReader.Text(r, "Repo")).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<ActivityCommit>> GetActivityAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, """
            SELECT h.Repo AS Repo, h.Sha AS Sha, h.At AS At, h.Author AS Author, t.Ticket AS Ticket
            FROM CommitHistory h LEFT JOIN CommitTickets t ON t.Repo = h.Repo AND t.Sha = h.Sha
            WHERE h.At >= @since
            """, new { since = Stamp(since) }, cancellationToken);
        var people = Aliases;
        return [.. rows.Select(r => new ActivityCommit(
            RowReader.Text(r, "Repo"), RowReader.Text(r, "Sha"),
            DateTimeOffset.Parse(RowReader.Text(r, "At"), CultureInfo.InvariantCulture),
            people.Resolve(RowReader.Text(r, "Author")), RowReader.OptionalText(r, "Ticket")))];
    }

    public async Task<IReadOnlySet<string>> GetReposWithoutReadmeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, "SELECT Name FROM Repos WHERE ReadmeText IS NULL OR ReadmeText = ''", null, cancellationToken);
        return rows.Select(r => RowReader.Text(r, "Name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private ContributorAliases Aliases => aliases?.Invoke() ?? ContributorAliases.None;

    public async Task<IReadOnlyList<BusMapGroup>> GetBusMapAsync(string? text, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await Query<BusMapRow>(connection, "SELECT Repo, Direction, Topic, Subscription, MessageType, SourceFile FROM BusLinks", null, cancellationToken);
        var groups = BusMapBuilder.Build(rows);
        return string.IsNullOrWhiteSpace(text) ? groups : [.. groups.Where(g => Mentions(g, text))];
    }

    public async Task<DependencyView?> GetDependenciesAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var exists = await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM Repos WHERE Name = @name", new { name }, cancellationToken: cancellationToken));
        if (exists == 0)
        {
            return null;
        }

        var p = new { name };
        var busRows = await Query<BusMapRow>(connection, "SELECT Repo, Direction, Topic, Subscription, MessageType, SourceFile FROM BusLinks", null, cancellationToken);
        return new DependencyView(
            name,
            [.. (await QueryRows(connection, "SELECT ConfigKey, Url, TargetRepo, SourceFile, Line, ResolvedBy, Candidates FROM ServiceLinks WHERE Repo = @name ORDER BY ConfigKey", p, cancellationToken)).Select(r => r.ToServiceLinkFact())],
            [.. (await QueryRows(connection, "SELECT Repo, ConfigKey, Url, SourceFile, Line, ResolvedBy FROM ServiceLinks WHERE TargetRepo = @name ORDER BY Repo", p, cancellationToken)).Select(r => r.ToInboundLink())],
            [.. BusMapBuilder.Build(busRows).Where(g => Participants(g).Any(x => x.Repo.Equals(name, StringComparison.OrdinalIgnoreCase)))],
            await Query<SharedDbObject>(connection, SharedDbSql, p, cancellationToken),
            [.. PackageLinkResolver.Resolve(await PackagesAsync(connection, cancellationToken))
                .Where(l => l.Publisher.Equals(name, StringComparison.OrdinalIgnoreCase) || l.Consumer.Equals(name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(l => l.Package, StringComparer.OrdinalIgnoreCase)]);
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT 'repo' AS Kind, Name AS Repo, COALESCE(ReadmeSummary, '') AS Detail FROM Repos
              WHERE Name LIKE @like {LikeEscape} OR ReadmeSummary LIKE @like {LikeEscape} OR ReadmeText LIKE @like {LikeEscape}
            UNION ALL SELECT 'endpoint', Repo, Method || ' ' || Route FROM Endpoints WHERE Route LIKE @like {LikeEscape}
            UNION ALL SELECT 'database', Repo, ObjectType || ' ' || ObjectName || ' (' || Operation || ')' FROM DbAccess
              WHERE ObjectName LIKE @like {LikeEscape}
            UNION ALL SELECT 'servicebus', Repo, Direction || ' ' || COALESCE(Topic, MessageType, Subscription, '') FROM BusLinks
              WHERE Topic LIKE @like {LikeEscape} OR MessageType LIKE @like {LikeEscape} OR Subscription LIKE @like {LikeEscape}
            LIMIT @limit
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, sql, new { like = Like(text), limit }, cancellationToken);
        return [.. rows.Select(r => r.ToSearchHit())];
    }

    public async Task<EstateData> GetEstateAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var repos = await connection.QueryAsync<string>(new CommandDefinition("SELECT Name FROM Repos ORDER BY Name", cancellationToken: cancellationToken));
        return new EstateData(
            [.. repos],
            [.. (await QueryRows(connection, "SELECT Repo, TargetRepo, ConfigKey, SourceFile, Line, ResolvedBy, Candidates FROM ServiceLinks", null, cancellationToken)).Select(r => r.ToEstateLink())],
            await Query<BusMapRow>(connection, "SELECT Repo, Direction, Topic, Subscription, MessageType, SourceFile FROM BusLinks", null, cancellationToken),
            [.. (await QueryRows(connection, "SELECT DISTINCT Repo, ObjectType, ObjectName, Operation, SourceFile FROM DbAccess ORDER BY Repo, ObjectName, CASE WHEN SourceFile LIKE '%.cs' THEN 0 WHEN SourceFile LIKE '%.sql' THEN 1 ELSE 2 END, SourceFile", null, cancellationToken)).Select(r => r.ToEstateDbUse())],
            await Query<EstateEndpoint>(connection, "SELECT Repo, Visibility, Method, Route, SourceFile FROM Endpoints", null, cancellationToken),
            await PackagesAsync(connection, cancellationToken),
            [.. (await QueryRows(connection, "SELECT Repo, ClientType, Method, Route, ConfigSection, SourceFile, Line, Problem, TargetRepo, TargetRoute, TargetEvidence, TargetConfidence FROM ClientCalls ORDER BY Repo, SourceFile, Line", null, cancellationToken))
                .Select(r => r.ToEstateClientCall())],
            [.. (await QueryRows(connection, "SELECT Repo, MessageType, Field, FieldType, Required, SourceFile, Line FROM MessageFields", null, cancellationToken))
                .Select(r => r.ToEstateMessageField())],
            [.. (await QueryRows(connection, "SELECT Repo, Kind, Value, SourceFile FROM RepoMeta WHERE Kind IN ('owner', 'test')", null, cancellationToken))
                .Select(r => new EstateMeta(RowReader.Text(r, "Repo"), new RepoMetaFact(RowReader.Text(r, "Kind"), RowReader.Text(r, "Value"), RowReader.Text(r, "SourceFile"))))],
            [.. (await QueryRows(connection, "SELECT Repo, Name, Platform, Workload, Root, Evidence, ProjectRoots FROM DeploymentUnits", null, cancellationToken))
                .Select(r => new EstateUnit(RowReader.Text(r, "Repo"), r.ToUnitFact()))],
            await EstateContributorsAsync(connection, cancellationToken));
    }

    private async Task<IReadOnlyList<EstateContributor>> EstateContributorsAsync(SqliteConnection connection, CancellationToken ct)
    {
        var people = Aliases;
        var rows = await QueryRows(connection, "SELECT Repo, Name, Commits, RecentCommits, LastCommit FROM Contributors ORDER BY Repo, Rank", null, ct);
        return [.. rows.GroupBy(r => RowReader.Text(r, "Repo"))
            .SelectMany(g => people.Merge(g.Select(r => r.ToContributorFact()), int.MaxValue).Select(c => new EstateContributor(g.Key, c)))];
    }

    public async Task<IReadOnlyList<RepoMetaFact>> GetRepoMetaAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await Query<RepoMetaFact>(connection, "SELECT Kind, Value, SourceFile FROM RepoMeta WHERE Repo = @name AND Kind NOT IN ('test', 'history', 'project', 'folder') ORDER BY Kind, Value", new { name }, cancellationToken);
    }

    public async Task<IReadOnlyList<RepoMetaFact>> GetRepoLayoutAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await Query<RepoMetaFact>(connection, "SELECT Kind, Value, SourceFile FROM RepoMeta WHERE Repo = @name AND Kind IN ('project', 'folder') ORDER BY SourceFile", new { name }, cancellationToken);
    }

    public async Task<IReadOnlyList<ChangeEntry>> GetChangesAsync(string? repo, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await Query<ChangeEntry>(connection,
            "SELECT At, Repo, Kind, ChangeType, Detail FROM Changes WHERE (@repo IS NULL OR Repo = @repo) ORDER BY At DESC, Repo, Kind LIMIT @limit",
            new { repo, limit }, cancellationToken);
    }

    public async Task<IReadOnlyList<RepoGaps>> GetGapsAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT r.Name AS Name,
              (CASE WHEN r.ReadmeText IS NOT NULL AND r.ReadmeText <> '' THEN 1 ELSE 0 END) AS HasReadme,
              (SELECT COUNT(*) FROM Hosting h WHERE h.Repo = r.Name) AS HostingCount,
              (SELECT COUNT(*) FROM Endpoints e WHERE e.Repo = r.Name) AS EndpointCount
            FROM Repos r ORDER BY r.Name
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, sql, null, cancellationToken);
        var unresolvedByRepo = (await Query<UnmatchedUrl>(connection, "SELECT Repo, Url FROM ServiceLinks WHERE TargetRepo IS NULL", null, cancellationToken))
            .Where(l => ServiceUrl.ShouldMatchARepo(l.Url, naming)).GroupBy(l => l.Repo, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var services = (await QueryRows(connection, "SELECT DISTINCT Repo FROM DeploymentUnits WHERE Workload = 'service'", null, cancellationToken))
            .Select(r => RowReader.Text(r, "Repo")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. rows.Select(r =>
        {
            var name = RowReader.Text(r, "Name");
            var gaps = RepoGapFinder.Find(
                RowReader.Number(r, "HasReadme") == 1, (int)RowReader.Number(r, "HostingCount"), (int)RowReader.Number(r, "EndpointCount"),
                unresolvedByRepo.GetValueOrDefault(name), IsUiName(name), name.StartsWith("db-", StringComparison.OrdinalIgnoreCase), services.Contains(name));
            return new RepoGaps(name, gaps);
        })];
    }

    private static bool IsUiName(string key) =>
        Loom.Mcp.Core.Sources.RepoKey.ShortName(key) is var name && name.EndsWith("appui", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-ui", StringComparison.OrdinalIgnoreCase) || name.Contains("-mfe", StringComparison.OrdinalIgnoreCase);

    private async Task<RepoDetail> WithExtrasAsync(SqliteConnection connection, RepoDetail detail, RepoDetail whole, CancellationToken ct)
    {
        var name = detail.Summary.Name;
        var meta = await Query<RepoMetaFact>(connection, "SELECT Kind, Value, SourceFile FROM RepoMeta WHERE Repo = @name AND Kind NOT IN ('test', 'history', 'project', 'folder') ORDER BY Kind, Value", new { name }, ct);
        var notes = await Query<RepoMetaFact>(connection, "SELECT Kind, Value, SourceFile FROM RepoMeta WHERE Repo = @name AND Kind = 'history'", new { name }, ct);
        var historyNote = notes.Count == 0 ? null : notes[0].Value;
        var role = RepoRoleClassifier.Classify(
            name, [.. whole.Hosting.Select(h => h.Kind)], [.. whole.Units.Select(u => u.Unit.Workload)],
            whole.Endpoints.Count(e => e.Visibility == "external"), whole.Endpoints.Count(e => e.Visibility == "internal"),
            whole.BusLinks.Count(b => b.Direction == "publishes"), whole.BusLinks.Count(b => b.Direction == "consumes"),
            whole.DbAccess.Any(d => d.Operation == "owns"));
        var unresolved = whole.ServiceLinks.Count(l => l.TargetRepo is null && ServiceUrl.ShouldMatchARepo(l.Url, naming));
        var gaps = RepoGapFinder.Find(
            !string.IsNullOrWhiteSpace(whole.Summary.ReadmeSummary), whole.Hosting.Count, whole.Endpoints.Count, unresolved,
            IsUiName(name), name.StartsWith("db-", StringComparison.OrdinalIgnoreCase), whole.Units.Any(u => u.Unit.Workload == "service"));
        var contributors = (await QueryRows(connection, "SELECT Repo, Name, Commits, RecentCommits, LastCommit FROM Contributors WHERE Repo = @name ORDER BY Rank", new { name }, ct))
            .Select(r => r.ToContributorFact())
            .ToList();
        contributors = [.. Aliases.Merge(contributors)];
        return detail with { Role = role, Meta = meta, Gaps = gaps, Contributors = contributors, ContributorNote = historyNote };
    }

    public async Task<string?> GetReadmeAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, "SELECT ReadmeText FROM Repos WHERE Name = @name", new { name }, cancellationToken);
        return rows.Count == 0 ? null : RowReader.OptionalText(rows[0], "ReadmeText");
    }

    public async Task<IReadOnlyList<RepoIdentity>> GetRepoIdentitiesAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await QueryRows(connection, "SELECT Name, COALESCE(ShortName, Name) AS ShortName, SourceId FROM Repos ORDER BY Name", null, cancellationToken);
        return [.. rows.Select(r => new RepoIdentity(RowReader.Text(r, "Name"), RowReader.Text(r, "ShortName"), RowReader.OptionalText(r, "SourceId")))];
    }

    public async Task<ScanStatus> GetScanStatusAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var row = await connection.QueryFirstOrDefaultAsync<ScanStatusRow>(new CommandDefinition(
            "SELECT StartedAt, FinishedAt, RepoCount, FailureCount, Failures FROM Scans ORDER BY Id DESC LIMIT 1", cancellationToken: cancellationToken));
        return row is null ? new ScanStatus(null, null, 0, 0, null) : row.ToStatus();
    }

    // Version can be NULL in every row, which typed binding cannot read.
    private static async Task<IReadOnlyList<EstatePackage>> PackagesAsync(SqliteConnection connection, CancellationToken ct) =>
        [.. (await QueryRows(connection, "SELECT DISTINCT Repo, Direction, Name, Version, Ecosystem FROM Packages", null, ct))
            .Select(r => new EstatePackage(RowReader.Text(r, "Repo"), RowReader.Text(r, "Direction"), RowReader.Text(r, "Name"), RowReader.OptionalText(r, "Version"), RowReader.Text(r, "Ecosystem")))];

    private const string SharedDbSql = """
        SELECT d.ObjectType, d.ObjectName, d.Repo, d.Operation FROM DbAccess d
        WHERE d.Repo <> @name AND d.ObjectType <> 'database' AND d.ObjectName NOT LIKE '(%'
          AND d.ObjectName IN (SELECT m.ObjectName FROM DbAccess m WHERE m.Repo = @name AND m.ObjectType <> 'database')
        GROUP BY d.ObjectType, d.ObjectName, d.Repo, d.Operation
        ORDER BY d.ObjectName, d.Repo
        """;

    private static async Task<List<IDictionary<string, object?>>> QueryRows(SqliteConnection connection, string sql, object? parameters, CancellationToken ct) =>
        [.. (await connection.QueryAsync(new CommandDefinition(sql, parameters, cancellationToken: ct))).Cast<IDictionary<string, object?>>()];

    private static async Task<IReadOnlyList<T>> Query<T>(SqliteConnection connection, string sql, object? parameters, CancellationToken ct) =>
        [.. await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: ct))];

    private static IEnumerable<BusParticipant> Participants(BusMapGroup group) =>
        group.Publishers.Concat(group.ProbablePublishers).Concat(group.Consumers).Concat(group.ConfiguredOnly);

    private static bool Mentions(BusMapGroup group, string text) =>
        group.Topics.Concat(group.MessageTypes)
            .Concat(Participants(group).SelectMany(p => new[] { p.Repo, p.Subscription ?? string.Empty }))
            .Any(v => v.Contains(text, StringComparison.OrdinalIgnoreCase));

    private static string? Like(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var escaped = text.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }
}
