namespace Loom.Mcp.Host.Persistence;

public static class CatalogueSchema
{
    public const string CreateAll = """
        CREATE TABLE IF NOT EXISTS Repos (
            Name TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
            Url TEXT NULL,
            Branch TEXT NULL,
            ReadmeSummary TEXT NULL,
            ReadmeText TEXT NULL,
            SourceId TEXT NULL,
            ShortName TEXT NULL);
        CREATE TABLE IF NOT EXISTS SecretRefs (
            Repo TEXT NOT NULL COLLATE NOCASE, Name TEXT NOT NULL COLLATE NOCASE, Kind TEXT NOT NULL,
            Confidence TEXT NOT NULL, Vault TEXT NULL, SourceFile TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS ReadmeBriefs (
            Repo TEXT NOT NULL PRIMARY KEY COLLATE NOCASE, TextHash TEXT NOT NULL, Brief TEXT NOT NULL, CreatedAt TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS RepoPurposes (
            Repo TEXT NOT NULL PRIMARY KEY COLLATE NOCASE, FactsHash TEXT NOT NULL, Purpose TEXT NOT NULL, CreatedAt TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Hosting (
            Repo TEXT NOT NULL COLLATE NOCASE, Kind TEXT NOT NULL, Evidence TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS DeploymentUnits (
            Repo TEXT NOT NULL COLLATE NOCASE, Name TEXT NOT NULL, Platform TEXT NOT NULL, Workload TEXT NOT NULL,
            Root TEXT NOT NULL, Evidence TEXT NOT NULL, ProjectRoots TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS UnitLinks (
            Repo TEXT NOT NULL COLLATE NOCASE, FromUnit TEXT NOT NULL, ToUnit TEXT NOT NULL, Protocol TEXT NOT NULL,
            Detail TEXT NULL, SourceFile TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Endpoints (
            Repo TEXT NOT NULL COLLATE NOCASE, Visibility TEXT NOT NULL, Method TEXT NOT NULL,
            Route TEXT NOT NULL, SourceFile TEXT NOT NULL, Line INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE IF NOT EXISTS ClientCalls (
            Repo TEXT NOT NULL COLLATE NOCASE, ClientType TEXT NOT NULL, Method TEXT NOT NULL, Route TEXT NULL,
            ConfigSection TEXT NULL, SourceFile TEXT NOT NULL, Line INTEGER NOT NULL, Problem TEXT NULL,
            TargetRepo TEXT NULL COLLATE NOCASE, TargetRoute TEXT NULL, TargetEvidence TEXT NULL, TargetConfidence TEXT NULL);
        CREATE TABLE IF NOT EXISTS DbAccess (
            Repo TEXT NOT NULL COLLATE NOCASE, ObjectType TEXT NOT NULL, ObjectName TEXT NOT NULL COLLATE NOCASE,
            Operation TEXT NOT NULL, SourceFile TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS BusLinks (
            Repo TEXT NOT NULL COLLATE NOCASE, Direction TEXT NOT NULL, Topic TEXT NULL COLLATE NOCASE,
            Subscription TEXT NULL, MessageType TEXT NULL, SourceFile TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS MessageFields (
            Repo TEXT NOT NULL COLLATE NOCASE, MessageType TEXT NOT NULL, Field TEXT NOT NULL, FieldType TEXT NOT NULL,
            Required INTEGER NOT NULL, SourceFile TEXT NOT NULL, Line INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS ServiceLinks (
            Repo TEXT NOT NULL COLLATE NOCASE, ConfigKey TEXT NOT NULL, Url TEXT NOT NULL,
            TargetRepo TEXT NULL COLLATE NOCASE, SourceFile TEXT NOT NULL, Line INTEGER NOT NULL DEFAULT 0,
            ResolvedBy TEXT NULL, Candidates TEXT NULL);
        CREATE TABLE IF NOT EXISTS Packages (
            Repo TEXT NOT NULL COLLATE NOCASE, Direction TEXT NOT NULL, Name TEXT NOT NULL COLLATE NOCASE, Version TEXT NULL, SourceFile TEXT NOT NULL, Ecosystem TEXT NOT NULL DEFAULT 'nuget');
        CREATE TABLE IF NOT EXISTS RepoMeta (
            Repo TEXT NOT NULL COLLATE NOCASE, Kind TEXT NOT NULL, Value TEXT NOT NULL, SourceFile TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Contributors (
            Repo TEXT NOT NULL COLLATE NOCASE, Name TEXT NOT NULL, Commits INTEGER NOT NULL, RecentCommits INTEGER NOT NULL,
            LastCommit TEXT NOT NULL, Rank INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS CommitHistory (
            Repo TEXT NOT NULL COLLATE NOCASE, Sha TEXT NOT NULL, At TEXT NOT NULL, Author TEXT NOT NULL, Subject TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS CommitTickets (
            Repo TEXT NOT NULL COLLATE NOCASE, Sha TEXT NOT NULL, Ticket TEXT NOT NULL COLLATE NOCASE);
        CREATE TABLE IF NOT EXISTS Changes (
            Id INTEGER PRIMARY KEY AUTOINCREMENT, At TEXT NOT NULL, Repo TEXT NOT NULL COLLATE NOCASE,
            Kind TEXT NOT NULL, ChangeType TEXT NOT NULL, Detail TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS SavedAnswers (
            Id TEXT NOT NULL PRIMARY KEY, Question TEXT NOT NULL, Markdown TEXT NOT NULL, CreatedAt TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Scans (
            Id INTEGER PRIMARY KEY AUTOINCREMENT, StartedAt TEXT NOT NULL, FinishedAt TEXT NOT NULL,
            RepoCount INTEGER NOT NULL, FailureCount INTEGER NOT NULL, Failures TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS AccessTokens (
            Id TEXT NOT NULL PRIMARY KEY, Owner TEXT NOT NULL COLLATE NOCASE, Name TEXT NOT NULL, Prefix TEXT NOT NULL,
            TokenHash TEXT NOT NULL UNIQUE, CreatedUtc TEXT NOT NULL, ExpiresUtc TEXT NOT NULL, LastUsedUtc TEXT NULL, RevokedUtc TEXT NULL);
        CREATE INDEX IF NOT EXISTS IX_AccessTokens_Owner ON AccessTokens (Owner);
        CREATE INDEX IF NOT EXISTS IX_SecretRefs_Name ON SecretRefs (Name);
        CREATE INDEX IF NOT EXISTS IX_SecretRefs_Repo ON SecretRefs (Repo);
        CREATE INDEX IF NOT EXISTS IX_DbAccess_ObjectName ON DbAccess (ObjectName);
        CREATE INDEX IF NOT EXISTS IX_Hosting_Repo ON Hosting (Repo);
        CREATE INDEX IF NOT EXISTS IX_DeploymentUnits_Repo ON DeploymentUnits (Repo);
        CREATE INDEX IF NOT EXISTS IX_UnitLinks_Repo ON UnitLinks (Repo);
        CREATE INDEX IF NOT EXISTS IX_Endpoints_Repo ON Endpoints (Repo);
        CREATE INDEX IF NOT EXISTS IX_ClientCalls_Repo ON ClientCalls (Repo);
        CREATE INDEX IF NOT EXISTS IX_DbAccess_Repo ON DbAccess (Repo);
        CREATE INDEX IF NOT EXISTS IX_BusLinks_Repo ON BusLinks (Repo);
        CREATE INDEX IF NOT EXISTS IX_MessageFields_Repo ON MessageFields (Repo);
        CREATE INDEX IF NOT EXISTS IX_ServiceLinks_Repo ON ServiceLinks (Repo);
        CREATE INDEX IF NOT EXISTS IX_RepoMeta_Repo ON RepoMeta (Repo);
        CREATE INDEX IF NOT EXISTS IX_Contributors_Repo ON Contributors (Repo);
        CREATE INDEX IF NOT EXISTS IX_Packages_Repo ON Packages (Repo);
        CREATE INDEX IF NOT EXISTS IX_Packages_Name ON Packages (Name);
        CREATE INDEX IF NOT EXISTS IX_Changes_Repo ON Changes (Repo);
        CREATE INDEX IF NOT EXISTS IX_CommitHistory_Repo ON CommitHistory (Repo, Sha);
        CREATE INDEX IF NOT EXISTS IX_CommitTickets_Repo ON CommitTickets (Repo, Sha);
        CREATE INDEX IF NOT EXISTS IX_CommitTickets_Ticket ON CommitTickets (Ticket);
        CREATE INDEX IF NOT EXISTS IX_ServiceLinks_TargetRepo ON ServiceLinks (TargetRepo);
        CREATE INDEX IF NOT EXISTS IX_BusLinks_Topic ON BusLinks (Topic);
        """;
}
