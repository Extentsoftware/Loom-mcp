using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class KeyVaultSecretExtractorTests
{
    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "contacts-api" };
        new KeyVaultSecretExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void A_literal_passed_to_the_vault_is_a_certain_secret()
    {
        var facts = Run(new() { ["Api/Setup.cs"] = "var id = await _vault.GetSecretAsync(\"nalanda-client-id\");\nvar s = vault.GetSecret(\"nalanda-client-secret\");" });

        facts.SecretRefs.Should().Contain(s => s.Name == "nalanda-client-id" && s.Kind == "code" && s.Confidence == "certain");
        facts.SecretRefs.Should().Contain(s => s.Name == "nalanda-client-secret");
    }

    [Fact]
    public void A_property_default_named_like_a_secret_name_is_probable()
    {
        var facts = Run(new() { ["Domain/WebhookConfiguration.cs"] = "public string EncryptionKeySecret { get; set; } = \"acme-shopfront-integration-api-webhook-encryption-key\";" });

        facts.SecretRefs.Should().ContainSingle(s => s.Name == "acme-shopfront-integration-api-webhook-encryption-key" && s.Kind == "setting" && s.Confidence == "probable");
    }

    [Fact]
    public void A_password_in_a_property_of_another_name_is_never_recorded()
    {
        var facts = Run(new() { ["Domain/Settings.cs"] = "public string ClientSecret { get; set; } = \"correct-horse-battery\";\npublic string Password = \"hunter2-hunter2\";" });

        facts.SecretRefs.Should().BeEmpty();
    }

    [Fact]
    public void An_appsettings_secret_name_is_read_and_a_plain_value_is_not()
    {
        var facts = Run(new() { ["Api/appsettings.json"] = "{ \"AzureAdB2C\": { \"KeyVaultSecretName\": \"b2c-client-secret\", \"ClientId\": \"abc\", \"Name\": \"x\" } }" });

        facts.SecretRefs.Should().ContainSingle(s => s.Name == "b2c-client-secret" && s.Kind == "setting" && s.Confidence == "probable");
    }

    [Fact]
    public void A_name_with_a_placeholder_is_a_pattern_kept_as_written()
    {
        var facts = Run(new() { ["Api/Setup.cs"] = "var c = vault.GetSecretAsync($\"acme-{env}-cache-connection\");" });

        facts.SecretRefs.Should().ContainSingle(s => s.Name == "acme-{env}-cache-connection" && s.Confidence == "pattern");
    }

    [Fact]
    public void Key_vault_app_setting_references_give_the_name_and_the_vault()
    {
        var facts = Run(new()
        {
            ["infra/app.json"] = "{ \"Db\": \"@Microsoft.KeyVault(SecretUri=https://acme-dev-kv.vault.azure.net/secrets/sql-password/abc123)\", \"B\": \"@Microsoft.KeyVault(VaultName=acme-dev-kv;SecretName=bus-key)\" }",
        });

        facts.SecretRefs.Should().Contain(s => s.Name == "sql-password" && s.Kind == "reference" && s.Vault == "acme-dev-kv");
        facts.SecretRefs.Should().Contain(s => s.Name == "bus-key" && s.Vault == "acme-dev-kv");
    }

    [Fact]
    public void Pipeline_secret_filters_and_az_calls_are_read_and_a_wildcard_is_not()
    {
        var facts = Run(new()
        {
            ["azure-pipelines.yml"] = """
                - task: AzureKeyVault@2
                  inputs:
                    SecretsFilter: 'sonar-token, ado-getcoverage-api'
                - task: AzureKeyVault@2
                  inputs:
                    SecretsFilter: '*'
                - script: az keyvault secret show --vault-name v --name acr-password --query value
                """,
        });

        facts.SecretRefs.Select(s => s.Name).Should().BeEquivalentTo("sonar-token", "ado-getcoverage-api", "acr-password");
        facts.SecretRefs.Should().OnlyContain(s => s.Kind == "pipeline");
    }

    [Fact]
    public void Csi_object_names_are_read_only_from_a_secret_provider_class()
    {
        var facts = Run(new()
        {
            ["charts/x/templates/spc.yaml"] = "kind: SecretProviderClass\nspec:\n  parameters:\n    objects: |\n      array:\n        - |\n          objectName: shopfront-sql-conn\n          objectType: secret",
            ["charts/x/templates/other.yaml"] = "objectName: not-a-secret",
        });

        facts.SecretRefs.Should().ContainSingle(s => s.Name == "shopfront-sql-conn" && s.Kind == "helm");
    }

    [Fact]
    public void The_vault_is_recorded_only_when_the_repo_names_exactly_one()
    {
        var one = Run(new() { ["a/appsettings.json"] = "{ \"KeyVault\": { \"Uri\": \"https://acme-dev-kv.vault.azure.net/\" } }", ["a/S.cs"] = "v.GetSecret(\"some-secret\");" });
        var two = Run(new() { ["a/appsettings.json"] = "{ \"A\": \"https://one-kv.vault.azure.net/\", \"B\": \"https://two-kv.vault.azure.net/\" }", ["a/S.cs"] = "v.GetSecret(\"some-secret\");" });

        one.SecretRefs.Should().ContainSingle(s => s.Name == "some-secret" && s.Vault == "acme-dev-kv");
        two.SecretRefs.Should().ContainSingle(s => s.Name == "some-secret" && s.Vault == null);
    }

    [Fact]
    public void A_name_that_is_only_a_variable_is_not_a_secret_name()
    {
        var facts = Run(new() { ["azure-pipelines.yml"] = "- script: az keyvault secret show --vault-name v --name $SECRET\n- script: az keyvault secret show --vault-name v --name $(secretName)\n- script: az keyvault secret show --vault-name v --name acme-$(environment)-key" });

        facts.SecretRefs.Should().ContainSingle(s => s.Name == "acme-$(environment)-key" && s.Confidence == "pattern");
    }

    [Fact]
    public void Test_projects_are_ignored()
    {
        var facts = Run(new() { ["Api.UnitTests/VaultTests.cs"] = "vault.Setup(x => x.GetSecretAsync(\"vault-secret-name\"));" });

        facts.SecretRefs.Should().BeEmpty();
    }
}
