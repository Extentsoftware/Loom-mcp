using FluentAssertions;
using Loom.Mcp.Host.Security;

namespace Loom.Mcp.Tests.Security;

public class B2CClientSecretResolverTests
{
    [Fact]
    public void An_explicit_secret_is_used_and_the_vault_is_not_read()
    {
        var vault = new FakeVault("from-vault");

        var secret = B2CClientSecretResolver.Resolve(new AzureAdB2COptions { ClientSecret = "local" }, vault);

        secret.Should().Be("local");
        vault.Requested.Should().BeNull();
    }

    [Fact]
    public void Without_an_explicit_secret_it_reads_the_named_secret_through_the_vault()
    {
        var vault = new FakeVault("from-vault");

        var secret = B2CClientSecretResolver.Resolve(new AzureAdB2COptions { KeyVaultSecretName = "my-secret" }, vault);

        secret.Should().Be("from-vault");
        vault.Requested.Should().Be("my-secret");
    }

    [Fact]
    public void Neither_a_secret_nor_a_secret_name_is_an_error()
    {
        var act = () => B2CClientSecretResolver.Resolve(new AzureAdB2COptions { KeyVaultSecretName = "" }, new FakeVault("x"));

        act.Should().Throw<InvalidOperationException>().WithMessage("*ClientSecret*");
    }

    private sealed class FakeVault(string value) : ISecretVault
    {
        public string? Requested { get; private set; }

        public Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
        {
            Requested = secretName;
            return Task.FromResult(value);
        }
    }
}
