using System.Security.Claims;
using Loom.Mcp.Host.Settings;
using FluentAssertions;

namespace Loom.Mcp.Tests.Settings;

public class SettingsAccessTests
{
    [Fact]
    public async Task With_sign_in_off_the_page_asks_for_the_setup_token()
    {
        using var h = new SettingsHarness();
        var access = h.AccessFor();

        (await access.EvaluateAsync()).Should().Be(AccessState.NeedsToken);
        access.Supply("wrong").Should().BeFalse();
        (await access.EvaluateAsync()).Should().Be(AccessState.NeedsToken);
        access.Supply(h.Token.Generated).Should().BeTrue();
        (await access.EvaluateAsync()).Should().Be(AccessState.Granted);
    }

    [Fact]
    public async Task The_signed_in_admin_gets_in_without_a_token_and_is_named_in_the_audit()
    {
        using var h = new SettingsHarness(authEnabled: true, adminEmail: "Admin@Example.com");
        var access = h.AccessFor(SettingsHarness.SignedIn("admin@example.com"));

        (await access.EvaluateAsync()).Should().Be(AccessState.Granted);
        access.Actor.Should().Be("admin@example.com");
    }

    [Fact]
    public async Task Someone_else_who_is_signed_in_is_refused_and_the_random_token_no_longer_works()
    {
        using var h = new SettingsHarness(authEnabled: true, adminEmail: "admin@example.com");
        var access = h.AccessFor(SettingsHarness.SignedIn("other@example.com"));

        (await access.EvaluateAsync()).Should().Be(AccessState.Denied);
        access.Supply(h.Token.Generated).Should().BeFalse();
        (await access.EvaluateAsync()).Should().Be(AccessState.Denied);
    }

    [Fact]
    public async Task An_email_the_provider_says_is_unverified_does_not_make_an_admin()
    {
        using var h = new SettingsHarness(authEnabled: true, adminEmail: "admin@example.com");
        var access = h.AccessFor(SettingsHarness.SignedIn("admin@example.com", new Claim("email_verified", "false")));

        (await access.EvaluateAsync()).Should().Be(AccessState.Denied);
    }

    [Fact]
    public async Task With_sign_in_on_but_no_admin_yet_a_signed_in_user_still_needs_the_token()
    {
        using var h = new SettingsHarness(authEnabled: true);
        var access = h.AccessFor(SettingsHarness.SignedIn("someone@example.com"));

        (await access.EvaluateAsync()).Should().Be(AccessState.NeedsToken);
        access.Supply(h.Token.Generated).Should().BeTrue();
        (await access.EvaluateAsync()).Should().Be(AccessState.Granted);
        access.Actor.Should().Contain("someone@example.com");
    }

    [Fact]
    public async Task An_operator_token_still_works_after_setup_as_a_way_back_in()
    {
        Environment.SetEnvironmentVariable("LOOM_SETUP_TOKEN", "operator-token-123");
        try
        {
            using var h = new SettingsHarness(authEnabled: true, adminEmail: "admin@example.com");
            var access = h.AccessFor(SettingsHarness.SignedIn("other@example.com"));

            (await access.EvaluateAsync()).Should().Be(AccessState.NeedsToken);
            access.Supply("operator-token-123").Should().BeTrue();
            (await access.EvaluateAsync()).Should().Be(AccessState.Granted);
        }
        finally
        {
            Environment.SetEnvironmentVariable("LOOM_SETUP_TOKEN", null);
        }
    }

    [Fact]
    public async Task A_token_that_stops_being_valid_stops_granting_access_to_a_page_already_open()
    {
        using var h = new SettingsHarness(authEnabled: true);
        var access = h.AccessFor(SettingsHarness.SignedIn("someone@example.com"));
        access.Supply(h.Token.Generated).Should().BeTrue();
        (await access.EvaluateAsync()).Should().Be(AccessState.Granted);

        h.Setup.CurrentValue.AdminEmail = "admin@example.com";

        (await access.EvaluateAsync()).Should().Be(AccessState.Denied);
    }
}
