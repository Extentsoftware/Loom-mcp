using System.Security.Claims;
using Loom.Mcp.Host.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;

namespace Loom.Mcp.Tests.Security;

public class UserEmailTests
{
    private static ClaimsPrincipal User(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Theory]
    [InlineData("emails", "b2c@example.com")]
    [InlineData("email", "oidc@example.com")]
    [InlineData("preferred_username", "upn@example.com")]
    public void Finds_the_email_whichever_claim_the_provider_uses(string claim, string value) =>
        UserEmail.Find(User(new Claim(claim, value))).Should().Be(value);

    [Fact]
    public void Skips_a_username_that_is_not_an_email_and_unverified_addresses_and_anonymous_users()
    {
        UserEmail.Find(User(new Claim("preferred_username", "jdoe"))).Should().BeNull();
        UserEmail.Find(User(new Claim("email", "a@example.com"), new Claim("email_verified", "false"))).Should().BeNull();
        UserEmail.Find(new ClaimsPrincipal(new ClaimsIdentity())).Should().BeNull();
        UserEmail.Find(null).Should().BeNull();
    }

    [Fact]
    public void Splits_a_typed_list() =>
        UserEmail.SplitList(" a@x.com; b@y.com,c@z.com \n").Should().Equal("a@x.com", "b@y.com", "c@z.com");

    [Theory]
    [InlineData("jo@example.com", true)]
    [InlineData("jo@EXAMPLE.org", true)]
    [InlineData("jo@other.com", false)]
    [InlineData("jo@sub.example.com", false)]
    public async Task The_domain_rule_matches_the_whole_domain_only(string email, bool allowed)
    {
        var requirement = new EmailDomainRequirement(["@example.com", "example.org"]);
        var context = new AuthorizationHandlerContext([requirement], User(new Claim("email", email)), null);

        await new EmailDomainAuthorizationHandler().HandleAsync(context);

        context.HasSucceeded.Should().Be(allowed);
    }

    [Fact]
    public async Task The_chats_own_internal_caller_passes_the_domain_rule()
    {
        var requirement = new EmailDomainRequirement(["example.com"]);
        var internalCaller = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "loom-chat")], SecurityExtensions.InternalScheme));
        var context = new AuthorizationHandlerContext([requirement], internalCaller, null);

        await new EmailDomainAuthorizationHandler().HandleAsync(context);

        context.HasSucceeded.Should().BeTrue();
    }
}
