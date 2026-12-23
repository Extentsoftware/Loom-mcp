namespace Loom.Mcp.Host.Security;

public static class VaultExtensions
{
    /// <summary>Registers Azure Key Vault. <c>KeyVault:Name</c>, or <c>KeyVault:NameFormat</c> with the environment name, picks the vault.</summary>
    public static IServiceCollection AddVault(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(KeyVaultOptions.SectionName).Get<KeyVaultOptions>() ?? new KeyVaultOptions();
        var name = !string.IsNullOrWhiteSpace(options.Name) ? options.Name : options.NameFormat;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("To read the sign-in secret from Key Vault, set KeyVault:Name (or KeyVault:NameFormat). Otherwise set the secret itself with AzureAdB2C:ClientSecret or Oidc:ClientSecret.");
        }

        services.AddSingleton<ISecretVault>(new AzureKeyVaultSecretVault(LoomEnvironment.Apply(configuration, name, "The Key Vault name")));
        return services;
    }
}
