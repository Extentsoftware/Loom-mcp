using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class DbAccessExtractorTests
{
    private static RepoFacts Run(string repo, string path, string text)
    {
        var facts = new RepoFacts { Name = repo };
        new DbAccessExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { [path] = text }), facts);
        return facts;
    }

    [Fact]
    public void Classifies_reads_writes_and_procedure_calls()
    {
        var facts = Run("goals-api", "Repo/GoalRepository.cs", """
            var sql = @"SELECT g.Id FROM [compliance].[Goals] g
                        JOIN account.Organisations o ON o.Id = g.OrgId
                        WHERE EXISTS (SELECT 1 FROM sys.objects)";
            await conn.ExecuteAsync("INSERT INTO compliance.Goals (Name) VALUES (@n)");
            await conn.QueryAsync("account.GetUsersByCommunityAccountId", p, commandType: CommandType.StoredProcedure);
            await conn.ExecuteAsync("EXEC security.RemoveUsers @id");
            """);

        facts.DbAccess.Select(d => $"{d.ObjectType} {d.ObjectName} {d.Operation}").Should().BeEquivalentTo(
            "table compliance.Goals read",
            "table compliance.Goals write",
            "table account.Organisations read",
            "procedure account.GetUsersByCommunityAccountId exec",
            "procedure security.RemoveUsers exec");
    }

    [Fact]
    public void Delete_from_counts_as_a_write_not_also_a_read()
    {
        var facts = Run("goals-api", "Repo/R.cs", "\"DELETE FROM compliance.EntityGoals WHERE Id = @id\"");

        facts.DbAccess.Should().ContainSingle().Which.Operation.Should().Be("write");
    }

    [Fact]
    public void Ignores_unqualified_names_such_as_ctes_and_prose()
    {
        var facts = Run("goals-api", "Repo/R.cs", "\"WITH Hierarchy AS (SELECT 1) SELECT * FROM Hierarchy\" // read from the cache");

        facts.DbAccess.Should().BeEmpty();
    }

    [Fact]
    public void A_db_repo_owns_what_its_migrations_create()
    {
        var facts = Run("db-acme-core", "Scripts/001.sql", """
            CREATE TABLE [account].[Users] (Id INT);
            CREATE OR ALTER PROCEDURE account.GetUsers AS SELECT 1 FROM account.Users;
            """);

        facts.DbAccess.Select(d => $"{d.ObjectType} {d.ObjectName} {d.Operation}").Should().BeEquivalentTo(
            "table account.Users owns",
            "procedure account.GetUsers owns");
    }
}
