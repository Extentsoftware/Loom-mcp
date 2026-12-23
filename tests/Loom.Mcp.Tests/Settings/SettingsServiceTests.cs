using Loom.Mcp.Host.Settings;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Dapper;

namespace Loom.Mcp.Tests.Settings;

public class SettingsServiceTests
{
    private const string Token = "Catalogue:GitHub:Token";

    private static async Task<SettingsAccess> UnlockedAsync(SettingsHarness h)
    {
        var access = h.AccessFor();
        access.Supply(h.Token.Generated).Should().BeTrue();
        (await access.EvaluateAsync()).Should().Be(AccessState.Granted);
        return access;
    }

    [Fact]
    public async Task A_secret_is_stored_encrypted_but_reaches_configuration_in_plain_text()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);

        var result = await h.Service.SaveAsync([new SettingEdit(Token, "ghp_secret_value")], access);

        result.Saved.Should().BeTrue();
        h.Configuration[Token].Should().Be("ghp_secret_value");
        var raw = h.Database.ReadAll().Single(s => s.Key == Token);
        raw.Secret.Should().BeTrue();
        raw.Value.Should().NotContain("ghp_secret_value");
    }

    [Fact]
    public async Task The_page_never_gets_a_secret_back_only_whether_it_is_set()
    {
        using var h = new SettingsHarness();
        await h.Service.SaveAsync([new SettingEdit(Token, "ghp_secret_value")], await UnlockedAsync(h));

        var view = h.Service.Describe().Single(v => v.Definition.Key == Token);

        view.Value.Should().BeNull();
        view.IsSet.Should().BeTrue();
        view.Source.Should().Be(SettingSource.Saved);
    }

    [Fact]
    public async Task A_blank_secret_keeps_the_saved_one_and_clear_removes_it()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await h.Service.SaveAsync([new SettingEdit(Token, "ghp_one")], access);

        await h.Service.SaveAsync([new SettingEdit(Token, "")], access);
        h.Configuration[Token].Should().Be("ghp_one");

        await h.Service.SaveAsync([new SettingEdit(Token, null, Clear: true)], access);
        h.Configuration[Token].Should().BeNull();
    }

    [Fact]
    public async Task A_blank_plain_setting_goes_back_to_the_default()
    {
        using var h = new SettingsHarness(new() { ["Catalogue:LocalRoot"] = @"C:\default" });
        var access = await UnlockedAsync(h);
        await h.Service.SaveAsync([new SettingEdit("Catalogue:LocalRoot", @"D:\repos")], access);
        h.Configuration["Catalogue:LocalRoot"].Should().Be(@"D:\repos");

        await h.Service.SaveAsync([new SettingEdit("Catalogue:LocalRoot", "")], access);

        h.Configuration["Catalogue:LocalRoot"].Should().Be(@"C:\default");
    }

    [Fact]
    public async Task Settings_that_are_not_in_the_catalogue_cannot_be_written()
    {
        using var h = new SettingsHarness();

        var result = await h.Service.SaveAsync([new SettingEdit("Logging:LogLevel:Default", "None")], await UnlockedAsync(h));

        result.Saved.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Contain("not a setting");
        h.Database.ReadAll().Should().BeEmpty();
    }

    [Fact]
    public async Task Bad_values_are_refused_and_nothing_is_saved()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);

        var result = await h.Service.SaveAsync(
            [new SettingEdit("Catalogue:Source", "Bitbucket"), new SettingEdit("Catalogue:ScanIntervalHours", "0"), new SettingEdit("Chat:Endpoint", "not a url"), new SettingEdit(SettingCatalogue.AdminEmail, "nobody")],
            access);

        result.Saved.Should().BeFalse();
        result.Errors.Should().HaveCount(4);
        h.Database.ReadAll().Should().BeEmpty();
    }

    [Fact]
    public async Task Sign_in_cannot_be_turned_on_without_an_admin_email_or_provider_settings()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);

        var without = await h.Service.SaveAsync([new SettingEdit(SettingCatalogue.AuthEnabled, "true")], access);
        var oidcIncomplete = await h.Service.SaveAsync(
            [new SettingEdit(SettingCatalogue.AuthEnabled, "true"), new SettingEdit(SettingCatalogue.AdminEmail, "a@example.com"), new SettingEdit(SettingCatalogue.AuthProvider, "Oidc")],
            access);
        var complete = await h.Service.SaveAsync(
            [
                new SettingEdit(SettingCatalogue.AuthEnabled, "true"), new SettingEdit(SettingCatalogue.AdminEmail, "a@example.com"), new SettingEdit(SettingCatalogue.AuthProvider, "Oidc"),
                new SettingEdit("Oidc:Authority", "https://idp.example.com"), new SettingEdit("Oidc:ClientId", "id"), new SettingEdit("Oidc:ClientSecret", "secret"),
            ],
            access);

        without.Errors.Should().Contain(e => e.Contains("Admin email", StringComparison.Ordinal));
        oidcIncomplete.Errors.Should().Contain(e => e.Contains("Authority", StringComparison.Ordinal)).And.Contain(e => e.Contains("Client secret", StringComparison.Ordinal));
        complete.Saved.Should().BeTrue();
        complete.RestartNeeded.Should().BeTrue();
        h.Service.RestartPending.Should().BeTrue();
    }

    [Fact]
    public async Task The_github_source_needs_an_owner_and_a_token()
    {
        using var h = new SettingsHarness();

        var result = await h.Service.SaveAsync([new SettingEdit("Catalogue:Source", "GitHub")], await UnlockedAsync(h));

        result.Errors.Should().HaveCount(2);
    }

    [Fact]
    public async Task An_environment_variable_wins_and_the_setting_shows_as_locked()
    {
        using var h = new SettingsHarness();
        var access = await UnlockedAsync(h);
        await h.Service.SaveAsync([new SettingEdit("Chat:Deployment", "saved-model")], access);
        Environment.SetEnvironmentVariable("Chat__Deployment", "env-model");
        try
        {
            h.Source.Provider.Refresh();
            var view = h.Service.Describe().Single(v => v.Definition.Key == "Chat:Deployment");
            var attempt = await h.Service.SaveAsync([new SettingEdit("Chat:Deployment", "other")], access);

            view.Source.Should().Be(SettingSource.Environment);
            view.Locked.Should().BeTrue();
            h.Configuration["Chat:Deployment"].Should().BeNull("the in-memory test configuration has no environment provider, and the saved value is skipped");
            attempt.Saved.Should().BeFalse();
            attempt.Errors.Single().Should().Contain("environment variable");
        }
        finally
        {
            Environment.SetEnvironmentVariable("Chat__Deployment", null);
        }
    }

    [Fact]
    public async Task Nobody_without_access_can_save()
    {
        using var h = new SettingsHarness();

        var result = await h.Service.SaveAsync([new SettingEdit("Chat:Deployment", "x")], h.AccessFor());

        result.Saved.Should().BeFalse();
        h.Database.ReadAll().Should().BeEmpty();
    }

    [Fact]
    public async Task Changes_are_audited_without_the_value()
    {
        using var h = new SettingsHarness();
        await h.Service.SaveAsync([new SettingEdit(Token, "ghp_secret_value"), new SettingEdit("Chat:Deployment", "gpt")], await UnlockedAsync(h));

        var audit = h.Service.RecentAudit();

        audit.Should().HaveCount(2).And.OnlyContain(a => a.Actor == "setup-token");
        audit.Select(a => a.Key).Should().BeEquivalentTo([Token, "Chat:Deployment"]);
        audit.Should().NotContain(a => a.Action.Contains("ghp_", StringComparison.Ordinal) || a.Action.Contains("gpt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_lost_key_ring_makes_secrets_count_as_unset_instead_of_stopping_the_app()
    {
        using var h = new SettingsHarness();
        await h.Service.SaveAsync([new SettingEdit(Token, "ghp_secret_value")], await UnlockedAsync(h));
        var otherKeys = SettingsProtector.Create(Path.Combine(Path.GetTempPath(), "loom-other-keys-" + Guid.NewGuid().ToString("N")));
        var provider = new SettingsConfigurationProvider(h.Database, otherKeys);

        provider.Load();

        provider.TryGet(Token, out _).Should().BeFalse();
    }

    [Fact]
    public async Task Test_connection_reports_how_many_repos_were_found()
    {
        using var h = new SettingsHarness();

        (await h.Service.TestSourceAsync(await UnlockedAsync(h), TestContext.Current.CancellationToken)).Should().Be("Connected: 2 repositories found.");
    }

    [Fact]
    public async Task Restart_stops_the_application_only_for_someone_with_access()
    {
        using var h = new SettingsHarness();

        (await h.Service.RestartAsync(h.AccessFor())).Should().BeFalse();
        h.Lifetime.StopRequested.Should().BeFalse();
        (await h.Service.RestartAsync(await UnlockedAsync(h))).Should().BeTrue();
        h.Lifetime.StopRequested.Should().BeTrue();
    }

    [Fact]
    public void The_database_holds_no_plain_text_secret_anywhere()
    {
        using var h = new SettingsHarness();
        h.Database.EnsureSchema();
        h.Database.Upsert(Token, h.Protector.Protect("ghp_secret_value"), true, "test");

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(Path.GetDirectoryName(h.Database.KeyFolder)!, "catalogue.db") }.ToString());
        connection.Open();

        connection.Query<string>("SELECT SettingValue FROM Settings").Should().ContainSingle().Which.Should().NotContain("ghp_");
    }
}
