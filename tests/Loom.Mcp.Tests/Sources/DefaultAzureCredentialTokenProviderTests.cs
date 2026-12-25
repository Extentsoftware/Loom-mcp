using Azure.Core;
using Azure.Identity;
using Loom.Mcp.Host.Sources;

namespace Loom.Mcp.Tests.Sources;

public sealed class DefaultAzureCredentialTokenProviderTests
{
    private sealed class ExpiredCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new CredentialUnavailableException("a very long list of everything that was tried");

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new CredentialUnavailableException("a very long list of everything that was tried");
    }

    [Fact]
    public async Task An_expired_sign_in_is_reported_briefly_as_no_credential()
    {
        var provider = new DefaultAzureCredentialTokenProvider(new ExpiredCredential());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetTokenAsync(CancellationToken.None));

        Assert.Contains("az login", error.Message, StringComparison.Ordinal);
        Assert.IsType<CredentialUnavailableException>(error.InnerException);
    }
}
