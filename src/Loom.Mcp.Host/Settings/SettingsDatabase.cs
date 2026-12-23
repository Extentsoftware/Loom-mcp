using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Host.Settings;

/// <summary>
/// The saved settings, kept in the catalogue's SQLite file. It is used before dependency injection exists (the configuration
/// provider reads it while the host is being built), so it opens its own connections.
/// </summary>
public sealed class SettingsDatabase(string databasePath)
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS Settings (
            SettingKey TEXT NOT NULL PRIMARY KEY,
            SettingValue TEXT NOT NULL,
            IsSecret INTEGER NOT NULL,
            UpdatedUtc TEXT NOT NULL,
            UpdatedBy TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Meta (
            MetaKey TEXT NOT NULL PRIMARY KEY,
            MetaValue TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS SettingsAudit (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            AtUtc TEXT NOT NULL,
            Actor TEXT NOT NULL,
            SettingKey TEXT NOT NULL,
            Action TEXT NOT NULL);
        """;

    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
    }.ToString();

    public string KeyFolder => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath)) ?? ".", "keys");

    public void EnsureSchema()
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        using var connection = Open();
        connection.Execute(Schema);
    }

    public IReadOnlyList<StoredSetting> ReadAll()
    {
        using var connection = Open();
        return [.. connection.Query<SettingRow>("SELECT SettingKey, SettingValue, IsSecret FROM Settings ORDER BY SettingKey").Select(ToStored)];
    }

    public void Upsert(string key, string value, bool secret, string actor)
    {
        using var connection = Open();
        connection.Execute(
            """
            INSERT INTO Settings (SettingKey, SettingValue, IsSecret, UpdatedUtc, UpdatedBy) VALUES (@key, @value, @secret, @at, @actor)
            ON CONFLICT(SettingKey) DO UPDATE SET SettingValue = @value, IsSecret = @secret, UpdatedUtc = @at, UpdatedBy = @actor
            """,
            new { key, value, secret = secret ? 1 : 0, at = Now(), actor });
    }

    public bool Delete(string key)
    {
        using var connection = Open();
        return connection.Execute("DELETE FROM Settings WHERE SettingKey = @key", new { key }) > 0;
    }

    public string? ReadMeta(string key)
    {
        using var connection = Open();
        return connection.QueryFirstOrDefault<string>("SELECT MetaValue FROM Meta WHERE MetaKey = @key", new { key });
    }

    public void WriteMeta(string key, string value)
    {
        using var connection = Open();
        connection.Execute(
            "INSERT INTO Meta (MetaKey, MetaValue) VALUES (@key, @value) ON CONFLICT(MetaKey) DO UPDATE SET MetaValue = @value",
            new { key, value });
    }

    public void Audit(string actor, string key, string action)
    {
        using var connection = Open();
        connection.Execute(
            "INSERT INTO SettingsAudit (AtUtc, Actor, SettingKey, Action) VALUES (@at, @actor, @key, @action)",
            new { at = Now(), actor, key, action });
    }

    public IReadOnlyList<SettingsAuditEntry> RecentAudit(int count)
    {
        using var connection = Open();
        return [.. connection
            .Query<AuditRow>("SELECT AtUtc, Actor, SettingKey, Action FROM SettingsAudit ORDER BY Id DESC LIMIT @count", new { count })
            .Select(r => new SettingsAuditEntry(DateTimeOffset.Parse(r.AtUtc, CultureInfo.InvariantCulture), r.Actor, r.SettingKey, r.Action))];
    }

    private static string Now() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    private static StoredSetting ToStored(SettingRow row) => new(row.SettingKey, row.SettingValue, row.IsSecret != 0);

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private sealed class SettingRow
    {
        public string SettingKey { get; set; } = string.Empty;

        public string SettingValue { get; set; } = string.Empty;

        public long IsSecret { get; set; }
    }

    private sealed class AuditRow
    {
        public string AtUtc { get; set; } = string.Empty;

        public string Actor { get; set; } = string.Empty;

        public string SettingKey { get; set; } = string.Empty;

        public string Action { get; set; } = string.Empty;
    }
}
