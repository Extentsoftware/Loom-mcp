namespace Loom.Mcp.Host.Settings;

/// <summary>The built-in settings that can be changed from the page. Discovery plugins add theirs through <see cref="SettingDefinitions"/>. Anything not listed here cannot be written, which keeps the store from becoming a way to override arbitrary configuration.</summary>
public static class SettingCatalogue
{
    public const string AdminEmail = "Setup:AdminEmail";
    public const string AuthEnabled = "Auth:Enabled";
    public const string AuthProvider = "Auth:Provider";
    public const string RepoSource = "Catalogue:Source";

    private static readonly string[] SourceChoices = ["Local", "AzureDevOps", "GitHub"];
    private static readonly string[] ProviderChoices = ["Oidc", "B2C"];
    private static readonly string[] ChatChoices = ["AzureOpenAI", "OpenAI", "OpenAICompatible", "Anthropic"];

    public static IReadOnlyList<SettingDefinition> Core { get; } =
    [
        new(AdminEmail, "Access", "Admin email(s)", "Who may open this page once sign-in is on. Separate several addresses with a semicolon. The sign-in provider has to vouch for the address.", NeedsRestart: false),
        new(AuthEnabled, "Access", "Require sign-in", "Needs an admin email and a configured sign-in provider first.", SettingKind.Bool, NeedsRestart: true),
        new(AuthProvider, "Access", "Sign-in provider", "Oidc is any standards-based provider (Entra ID, Google, Okta, Auth0 and so on). B2C is Azure AD B2C.", SettingKind.Choice, NeedsRestart: true, Choices: ProviderChoices),
        new("Auth:AllowedEmailDomains", "Access", "Allowed email domains", "Optional. Only these domains may use the site and /mcp, for example example.com;example.org. Blank means any signed-in user.", NeedsRestart: true),
        new("Auth:Permission", "Access", "Required permission", "Optional. The signed-in user must hold this value in the claim named below. Blank means any signed-in user.", NeedsRestart: true),
        new("Auth:PersonalTokens", "Access", "Personal access tokens", "Lets signed-in users make tokens on the Tokens page for agents that cannot sign in through the provider. Default: on.", SettingKind.Bool, NeedsRestart: true, Default: "true"),
        new("Auth:PersonalTokenMaxDays", "Access", "Longest token life (days)", "The most days a personal access token may be valid for. Default: 365.", SettingKind.Number, NeedsRestart: true, Default: "365"),
        new("Auth:PermissionClaim", "Access", "Permission claim", "The claim that carries permissions. Default: permissions.", NeedsRestart: true),

        new("AzureAdB2C:Instance", "Sign-in: B2C", "Instance", "For example https://contoso.b2clogin.com/. A {0} is replaced by the environment name (see Loom:EnvironmentKey).", NeedsRestart: true),
        new("AzureAdB2C:Domain", "Sign-in: B2C", "Domain", "For example contoso.onmicrosoft.com.", NeedsRestart: true),
        new("AzureAdB2C:ClientId", "Sign-in: B2C", "Client ID", "The B2C application registration.", NeedsRestart: true),
        new("AzureAdB2C:ClientSecret", "Sign-in: B2C", "Client secret", "Leave unset to read it from Key Vault (the next two settings).", Secret: true, NeedsRestart: true),
        new("AzureAdB2C:KeyVaultSecretName", "Sign-in: B2C", "Key Vault secret name", "The secret in Key Vault that holds the client secret. Used when the client secret above is blank.", NeedsRestart: true),
        new("KeyVault:Name", "Sign-in: B2C", "Key Vault name", "The vault, without .vault.azure.net. Access is by the app's managed identity, or your own sign-in on a laptop.", NeedsRestart: true),
        new("AzureAdB2C:AgentClientId", "Sign-in: B2C", "Agent client ID", "Optional second registration (public client, PKCE) for MCP clients such as Claude Code or Cursor.", NeedsRestart: true),

        new("Oidc:Authority", "Sign-in: OpenID Connect", "Authority", "The issuer URL, for example https://login.microsoftonline.com/<tenant>/v2.0 or https://accounts.google.com.", NeedsRestart: true),
        new("Oidc:ClientId", "Sign-in: OpenID Connect", "Client ID", "A web application registration. Its redirect URI is https://<this host>/signin-oidc.", NeedsRestart: true),
        new("Oidc:ClientSecret", "Sign-in: OpenID Connect", "Client secret", "The registration's secret.", Secret: true, NeedsRestart: true),
        new("Oidc:Audience", "Sign-in: OpenID Connect", "API audience", "Optional. The audience that bearer tokens for /mcp must carry. Defaults to the client ID.", NeedsRestart: true),

        new(RepoSource, "Repository source", "Source", "Where repositories are read from. Local scans folders on this machine.", SettingKind.Choice, Choices: SourceChoices),
        new("Catalogue:LocalRoot", "Repository source", "Local root folder", "Local source only: the folder that holds the cloned repos."),
        new("Catalogue:AzureDevOps:Organization", "Repository source", "Azure DevOps organisation", "The part after dev.azure.com/."),
        new("Catalogue:AzureDevOps:Project", "Repository source", "Azure DevOps project", "Every repo in this project is scanned."),
        new("Catalogue:AzureDevOps:Pat", "Repository source", "Azure DevOps PAT", "Code (read) is enough to scan; add Build and Environment (read) for the pipeline views. Blank uses the app's managed identity.", Secret: true),
        new("Catalogue:GitHub:Owner", "Repository source", "GitHub organisation or user", "Every repo it owns that the token can read is scanned (archived repos are skipped)."),
        new("Catalogue:GitHub:Token", "Repository source", "GitHub token", "A fine-grained token with read access to Contents and Metadata, or a classic token with repo scope.", Secret: true),
        new("Catalogue:GitHub:ApiUrl", "Repository source", "GitHub API URL", "Only for GitHub Enterprise Server, for example https://github.example.com/api/v3. Blank means github.com."),
        new("Catalogue:ServicePrefixes", "Repository source", "Platform name prefixes", "Optional. Prefixes your repos and services share, for example acme (separate several with semicolons). They help tell your services from third-party ones and group repos into systems. Re-scan after changing.", NeedsRestart: true),
        new("Catalogue:ScanIntervalHours", "Repository source", "Scan every (hours)", "How often the catalogue refreshes on its own.", SettingKind.Number, NeedsRestart: true),

        new("Chat:Provider", "Chat model", "Provider", "Which service answers questions in the chat: Azure OpenAI, OpenAI, OpenAICompatible (Ollama, vLLM, LM Studio, OpenRouter or any server that speaks the OpenAI API) or Anthropic (Claude).", SettingKind.Choice, Choices: ChatChoices),
        new("Chat:Endpoint", "Chat model", "Endpoint", "Azure OpenAI: the resource endpoint, for example https://my-resource.openai.azure.com/. OpenAICompatible: the base URL, for example http://localhost:11434/v1. OpenAI and Anthropic: only to go through a gateway."),
        new("Chat:Deployment", "Chat model", "Deployment or model", "The Azure OpenAI deployment name, or the model name for the other providers, for example gpt-5, llama3.1 or claude-sonnet-4-5. The model must support tool calling."),
        new("Chat:ApiKey", "Chat model", "API key", "Needed for OpenAI and Anthropic. Optional for OpenAICompatible. Azure OpenAI without a key signs in with the app's managed identity.", Secret: true),
        new("Chat:Api", "Chat model", "OpenAI API", "Responses or ChatCompletions. Blank means Responses for Azure OpenAI and OpenAI, and ChatCompletions for OpenAICompatible, which is all most servers offer."),
        new("Chat:MaxOutputTokens", "Chat model", "Longest reply (tokens)", "Anthropic only: the most tokens Claude may write in one reply. Default: 8192.", SettingKind.Number, Default: "8192"),
        new("Chat:McpUrl", "Chat model", "MCP URL", "The catalogue MCP endpoint the chat calls. Normally this host's own /mcp.", NeedsRestart: true),
    ];

    public static SettingDefinition? Find(string key) =>
        Core.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase));
}
