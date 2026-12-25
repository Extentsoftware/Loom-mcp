using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Dapper;
using FluentAssertions;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Tests.Persistence;

public sealed class SqliteConnectionFactoryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"loom-{Guid.NewGuid():N}");

    [Fact]
    public async Task Creates_the_database_folder_when_it_does_not_exist()
    {
        var path = Path.Combine(_folder, "nested", "catalogue.db");
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = path }));

        await factory.InitialiseAsync(TestContext.Current.CancellationToken);

        File.Exists(path).Should().BeTrue();
    }

    [Fact]
    public async Task A_bare_file_name_still_opens_in_the_working_directory()
    {
        var name = $"catalogue-{Guid.NewGuid():N}.db";
        try
        {
            var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = name }));

            await factory.InitialiseAsync(TestContext.Current.CancellationToken);

            File.Exists(Path.Combine(Directory.GetCurrentDirectory(), name)).Should().BeTrue();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(name);
        }
    }

    [Fact]
    public async Task A_database_from_an_earlier_version_gains_the_endpoint_line_column()
    {
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(_folder);
        var factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = Path.Combine(_folder, "old.db") }));
        await using (var old = await factory.OpenAsync(ct))
        {
            await old.ExecuteAsync("CREATE TABLE Endpoints (Repo TEXT NOT NULL, Visibility TEXT NOT NULL, Method TEXT NOT NULL, Route TEXT NOT NULL, SourceFile TEXT NOT NULL); INSERT INTO Endpoints VALUES ('a', 'external', 'GET', '/x', 'X.cs')");
        }

        await factory.InitialiseAsync(ct);
        await factory.InitialiseAsync(ct);

        await using var connection = await factory.OpenAsync(ct);
        (await connection.ExecuteScalarAsync<long>("SELECT Line FROM Endpoints")).Should().Be(0);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
