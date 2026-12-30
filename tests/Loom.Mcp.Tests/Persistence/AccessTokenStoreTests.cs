using FluentAssertions;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Security;
using Loom.Mcp.Tests.Support;
using Microsoft.Data.Sqlite;

namespace Loom.Mcp.Tests.Persistence;

public sealed class AccessTokenStoreTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"tokens-{Guid.NewGuid():N}.db");
    private readonly MovableClock _clock = new(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));
    private SqliteConnectionFactory _factory = null!;
    private SqliteAccessTokenStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = new SqliteConnectionFactory(Microsoft.Extensions.Options.Options.Create(new CatalogueOptions { DatabasePath = _path }));
        await _factory.InitialiseAsync(TestContext.Current.CancellationToken);
        _store = new SqliteAccessTokenStore(_factory, _clock);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_new_token_is_found_by_its_value_and_acts_for_its_owner()
    {
        var made = await _store.CreateAsync("ann@example.com", "claude code", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);

        var found = await _store.FindActiveAsync(made.Value, TestContext.Current.CancellationToken);

        made.Value.Should().StartWith(AccessTokenFormat.Prefix).And.HaveLength(AccessTokenFormat.Prefix.Length + 43);
        found.Should().NotBeNull();
        found!.Owner.Should().Be("ann@example.com");
        found.Name.Should().Be("claude code");
        found.ExpiresUtc.Should().Be(_clock.GetUtcNow().AddDays(30));
    }

    [Fact]
    public async Task The_value_is_never_stored()
    {
        var made = await _store.CreateAsync("ann@example.com", "n", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);

        await using var connection = await _factory.OpenAsync(TestContext.Current.CancellationToken);
        var command = connection.CreateCommand();
        command.CommandText = "SELECT group_concat(Id || Owner || Name || Prefix || TokenHash, '|') FROM AccessTokens";
        var everything = (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;

        everything.Should().NotContain(made.Value);
        everything.Should().Contain(AccessTokenFormat.Hash(made.Value));
        made.Info.Prefix.Should().Be(made.Value[..(AccessTokenFormat.Prefix.Length + 4)]);
    }

    [Fact]
    public async Task An_unknown_or_malformed_value_finds_nothing()
    {
        await _store.CreateAsync("ann@example.com", "n", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);

        (await _store.FindActiveAsync(AccessTokenFormat.Generate(), TestContext.Current.CancellationToken)).Should().BeNull();
        (await _store.FindActiveAsync("eyJhbGciOi.not-ours", TestContext.Current.CancellationToken)).Should().BeNull();
        (await _store.FindActiveAsync(string.Empty, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task An_expired_token_stops_working()
    {
        var made = await _store.CreateAsync("ann@example.com", "n", TimeSpan.FromDays(1), TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));

        (await _store.FindActiveAsync(made.Value, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task A_revoked_token_stops_working_and_only_its_owner_can_revoke_it()
    {
        var made = await _store.CreateAsync("ann@example.com", "n", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);

        var byOther = await _store.RevokeAsync("bob@example.com", made.Info.Id, TestContext.Current.CancellationToken);
        var stillWorks = await _store.FindActiveAsync(made.Value, TestContext.Current.CancellationToken);
        var byOwner = await _store.RevokeAsync("ANN@example.com", made.Info.Id, TestContext.Current.CancellationToken);
        var after = await _store.FindActiveAsync(made.Value, TestContext.Current.CancellationToken);

        byOther.Should().BeFalse();
        stillWorks.Should().NotBeNull();
        byOwner.Should().BeTrue();
        after.Should().BeNull();
    }

    [Fact]
    public async Task A_deleted_token_is_gone_and_only_its_owner_can_delete_it()
    {
        var made = await _store.CreateAsync("ann@example.com", "n", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);

        var byOther = await _store.DeleteAsync("bob@example.com", made.Info.Id, TestContext.Current.CancellationToken);
        var stillWorks = await _store.FindActiveAsync(made.Value, TestContext.Current.CancellationToken);
        var byOwner = await _store.DeleteAsync("ANN@example.com", made.Info.Id, TestContext.Current.CancellationToken);
        var after = await _store.FindActiveAsync(made.Value, TestContext.Current.CancellationToken);
        var list = await _store.ListAsync("ann@example.com", TestContext.Current.CancellationToken);

        byOther.Should().BeFalse();
        stillWorks.Should().NotBeNull();
        byOwner.Should().BeTrue();
        after.Should().BeNull();
        list.Should().BeEmpty();
    }

    [Fact]
    public async Task A_revoked_token_can_still_be_deleted()
    {
        var made = await _store.CreateAsync("ann@example.com", "n", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);
        await _store.RevokeAsync("ann@example.com", made.Info.Id, TestContext.Current.CancellationToken);

        (await _store.DeleteAsync("ann@example.com", made.Info.Id, TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public async Task Listing_shows_only_the_owners_tokens_newest_first_with_last_use()
    {
        var first = await _store.CreateAsync("ann@example.com", "first", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _store.CreateAsync("ann@example.com", "second", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);
        await _store.CreateAsync("bob@example.com", "bobs", TimeSpan.FromDays(30), TestContext.Current.CancellationToken);
        await _store.FindActiveAsync(first.Value, TestContext.Current.CancellationToken);

        var list = await _store.ListAsync("ann@example.com", TestContext.Current.CancellationToken);

        list.Select(t => t.Name).Should().Equal("second", "first");
        list.Single(t => t.Name == "first").LastUsedUtc.Should().Be(_clock.GetUtcNow());
        list.Single(t => t.Name == "second").LastUsedUtc.Should().BeNull();
    }
}
