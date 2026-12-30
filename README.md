# Loom MCP: repo catalogue MCP server

[![build](https://github.com/Extentsoftware/Loom-mcp/actions/workflows/build.yml/badge.svg)](https://github.com/Extentsoftware/Loom-mcp/actions/workflows/build.yml) [MIT licence](LICENSE)

An MCP server that answers "how do our repos link together?". It scans repos, extracts facts by static analysis,
stores them in a local SQLite database, and serves them as read-only MCP tools so agents can understand the whole
system instead of one repo at a time. The same catalogue has a web explorer and a chat for people.

## What it can do

**Understand the estate**

- Say what each repo is, what it deploys, how it runs and how to build it.
- Show who exposes a route, who calls a service, which repos touch a table or stored procedure, and who publishes and
  consumes each Service Bus topic and message.
- Draw it: connections per deployment with pan and zoom, systems, and flows traced hop by hop.
- Cover SQL Server, Elasticsearch, Cosmos DB, Redis, NuGet packages between repos, Key Vault secret names and PlatformIO firmware.
- Read from Azure DevOps, GitHub and local folders at once, and keep separate estates apart in groups.

**Judge a change before you make it**

- [What breaks](#change-reports): pass a `git diff` and get the routes, message fields, tables, settings and packages it
  touches, who depends on each, a rollout order, the deployment units changed and the tests to run.
- [Impact](#mcp-tools): what is affected if a repo, table, topic, message, endpoint or package changes.
- [Message contracts](#message-contracts): where a publisher's copy of a message differs from a consumer's.
- [Promotion readiness](#pipeline-status-and-promotion-readiness): what is deployed in each stage, and what must go first.

**Look back**

- [Change history](#change-history): the merged work in a repo grouped by ticket key, and every repo that changed under a ticket.

**Know who to ask, and how far to trust the answer**

- [CODEOWNERS owners](#owners-and-tests) and [recent contributors](#recent-contributors) beside affected repos.
- [A confidence and the source file](#how-far-to-trust-a-link) on links, and the scan's age, failures and unmatched
  links on impact answers, so that "nothing found" is not read as "safe".
- A list of what the catalogue probably misses about each repo.

It reads code and configuration without running anything, and it is read-only: it never changes a repo or deploys.

<img width="1094" height="952" alt="image" src="https://github.com/user-attachments/assets/3ddbbcb2-84f9-45c9-8744-7524e4b11c03" />


## What it learns about each repo

| Fact | Source |
| --- | --- |
| README summary | shallowest `README.md` (title and first paragraph) |
| Hosting: `container-image`, `kubernetes`, `helm-chart`, `azure-function`, `azure-container-app`, `azure-pipeline` | Dockerfile, k8s manifests, `Chart.yaml`, Functions packages and `host.json`, bicep/yaml/tf, pipeline files |
| Embedded firmware: each `platformio.ini` as a `firmware` deployment with its board, framework, LoRaWAN region and libraries | `platformio.ini`. Build flag values are never stored |
| NuGet, npm and Python packages used, at what version, and which repos are behind the newest one in the catalogue (the Packages page) | `.csproj`, `packages.config`, `package.json`, `requirements*.txt`, `pyproject.toml`. No package registry is asked |
| NuGet packages built and used, so changing a shared library shows the repos that depend on it | `.csproj`, `.nuspec`, `packages.config`, `Directory.Packages.props`. A library that only a pipeline packs is labelled "probably publishes" |
| `service-name` | Helm chart name. This is the in-cluster DNS name (`http://billing-api-{env}`), so it links a URL to a repo |
| Exposed endpoints, with `external` or `internal` (pod-to-pod) | controllers, minimal APIs, Functions HTTP triggers. Internal means the route, file or controller name contains "internal" |
| Databases, tables, stored procedures: `connects`, `read`, `write`, `exec`, `owns` | `appsettings*.json`, SQL in `.cs` and `.sql` (schema-qualified names only), `CREATE TABLE/PROC` in `db-*` repos |
| Service Bus: publishers, consumers, subscriptions, message types | `appsettings*.json` topics and subscriptions, MassTransit `IConsumer<T>` / `Publish` / `SetEntityName`, raw `ServiceBusSender`/`Processor` |
| Service-to-service HTTP calls | URLs in `appsettings*.json`, resolved to a repo by chart name, then host, then config section name |
| Client calls to endpoints | requests made by `HttpClient` classes, matched on method and path to an endpoint of the service their typed registration (`AddHttpClient<...>`) is configured for. See "Client calls" below |
| Message fields | records and public properties of message types. See "Message contracts" below |
| Owners and tests | `CODEOWNERS`, and test files by name. See "Owners and tests" below |
| Recent contributors | the default branch's commit history. See "Recent contributors" below |
| Change history and ticket keys | the same commit history. See "Change history" below |

Everything is heuristic. A link that cannot be matched, or matches more than one repo, is left unresolved rather than
guessed. Test projects and `appsettings.Development.json` / `.Local.json` are ignored.

## MCP tools

All read-only.

| Tool | Use |
| --- | --- |
| `catalogue_list_repos(text?, hosting?)` | find a repo; one-line summary, hosting kinds, counts |
| `catalogue_get_repo(name, unit?, full?)` | what one repo is and how it runs. The default view is compact (long lists capped, most used or most exposed first, hosting evidence left out, a `note` saying what was omitted); `full=true` returns everything. Includes owners and recent contributors |
| `catalogue_get_repo_overview(name)` | one Markdown document with the same headings for every repo: purpose, place in the system, what is inside, build and run, who to ask and gaps. Built from the scanned facts; where a README is under 600 characters the chat model also infers a purpose at scan time, labelled as inferred |
| `catalogue_get_readme(name, full?)` | the README. READMEs of 2,000 characters or more come back as an AI-written brief made at scan time (`kind: "brief"`); shorter ones come back whole. `full=true` always returns the whole text. The repo page still shows the full README |
| `catalogue_get_dependencies(name, topSharedRepos?, topBusChannels?, allDatabaseObjects?)` | calls out, called by (each caller with a one-line summary), the 6 busiest bus channels (`busChannelsOmitted` counts the rest; 0 lists all), and shared database objects counted per repo with examples (top 15 repos by default; `allDatabaseObjects` lists every row) |
| `catalogue_find_endpoints(text?, visibility?, repo?, limit?)` | which repo exposes a route |
| `catalogue_find_database_usage(text?, repo?, limit?)` | which repos touch a table or procedure |
| `catalogue_find_secret_usage(text?, repo?, limit?)` | which Key Vault secret names repos ask for (never values), how each was found and how sure we are |
| `catalogue_analyse_changes(repo, diff, stage?)` | what a `git diff` touches that others depend on, a rollout order, the deployment units and tests involved, and the changed files nothing is known about. With a stage, what is deployed there |
| `catalogue_get_message_contract(message)` | the fields each repo declares for a message, and where a publisher's copy differs from a consumer's |
| `catalogue_get_servicebus_map(text?)` | who publishes and subscribes to a topic or message type |
| `catalogue_search(text, limit?)` | free text across all of the above |
| `catalogue_list_systems()` | repos grouped into systems (by name prefix, probable) with links between systems |
| `catalogue_get_impact(kind, name)` | what is affected if a repo, table, topic, message type, endpoint or package changes. Items carry confidence and evidence; notes give the scan's age and failures |
| `catalogue_trace_flow(repo, depth?, direction?)` | calls and messages followed hop by hop, downstream or upstream, each with its evidence |
| `catalogue_compare_repos(a, b)` | two repos side by side: shared tables, topics, dependencies, hosting |
| `catalogue_get_recent_changes(repo?, limit?)` | what changed between scans |
| `catalogue_get_history(repo?, ticket?, since?, limit?)` | merged work grouped by ticket, for a repo or a ticket |
| `catalogue_get_pipeline_status(repo?, stage?)` | latest deployment per pipeline in each stage, by default DEV, UAT and PROD (live from Azure DevOps) |
| `catalogue_get_promotion_readiness(repo, stage)` | what must already be deployed before promoting a repo to a stage |
| `catalogue_get_gaps(repo?)` | where the catalogue probably knows less than it should |
| `catalogue_get_glossary()` | plain-English meanings of the terms used |
| `catalogue_get_scan_status()` | last scan time, repo count, failures |

Service Bus channels group topics (from config) with message types (from code) where one place names both.
Message types match on their short name, unless the estate holds that name in two namespaces: then they are separate
types, and a mention with no namespace joins neither. A namespace is recorded only when the repo's code proves it
(written out, a `using` alias, or a declaration in the repo that the file can see).
`probablePublishers` are repos that name a topic only in config but publish elsewhere in code: likely, not proven.

### Change reports

`catalogue_analyse_changes(repo, diff, stage?)` takes the output of `git diff base...head` and matches its files to what
the catalogue read from them.

| The diff touches | The report names |
| --- | --- |
| a file that serves routes | the client calls matched to them. Breaking if a route declaration was removed or changed |
| a message type or a publisher | who consumes and publishes it. Breaking if a type or field is removed, renamed or retyped, or a namespace changes |
| SQL or FluentMigrator, or code that writes a table | the other repos that use it. Breaking if something is dropped or renamed |
| a setting that points at a service | that service |
| code in a repo that builds a NuGet package | the repos that use the package |

Findings come with a rollout order for the breaking ones, the deployment units changed, test files matched by name, owners
and contributors, and the changed files nothing is known about. With a `stage`, it adds what is deployed there. The match
is by file against the last scan, not by line, so a file with nothing catalogued is not proven safe. The report is
available through MCP and the chat; it has no page of its own.

### Message contracts

Fields are read from records and public properties of types that the bus code uses or whose names end in Event, Command or
Message. A consumer is compared with a publisher only where each has its own copy of the type; a type from a shared package is
not compared. Inherited fields and serialiser settings are not read, so treat a difference as something to check.

### Owners and tests

Affected repos carry their CODEOWNERS owners, and the test files named after the file in question (`OrderServiceTests.cs` for
`OrderService.cs`). This is a naming match, not coverage.

### Recent contributors

Each scan counts the commits on a repo's default branch over the last 12 months (up to 2,000, merges included), ranking the last 90 days
higher, and keeps the top ten names with their counts and latest commit date. Email addresses are used to merge a person's
commits and are not stored. Merges and bots are left out; Azure DevOps does not list a commit's parents, so merges there are
recognised by their message. It shows who has been active, not who owns the code.

History comes from the GitHub or Azure DevOps commits API, using the access the scan already has, or from `git log` for a
local folder, which needs git on the PATH. A repo whose history cannot be read is still catalogued and says why.

A local folder is read from its default branch (`origin/HEAD`, else `origin/main` or `origin/master`, else, for a clone with no remote, the local
`main` or `master`), never from whatever is checked out, so it is only as current as the last fetch.

### Change history

The same scan keeps each commit of the last 12 months that reached the default branch: its id, commit date, author, first line and
the ticket keys (`ABC-123`) anywhere in its message. Merge commits are kept only when they name a ticket, except that Azure
DevOps does not say which commits are merges, so its `Merged PR n` commits are all kept and can be counted beside the commits
they merged. A commit date can be earlier than the day the work was merged. Work on a feature
branch or in an open pull request is not read, and commits by bots are left out. Set `Catalogue:TicketPrefixes` (for example
`ABC;XYZ`) if other things in your messages look like keys; a change applies after a restart and a scan.

`catalogue_get_history` answers by repo or by ticket. Repos that changed under one ticket are related in time, not proven to
depend on each other; a ticket across five or more repos is marked broad. Loom does not read Jira. Azure DevOps may shorten
long messages in its commit list, so a key low in a message can be missed there.

### Client calls

A call is matched only when all three are readable: the path (a literal, constant, interpolated string, concatenation or
`string.Format`), the configuration section the typed client is registered with, and one repo that section's URL points to.
`catalogue_get_impact(endpoint, ...)` then names the caller with file and line, and the endpoint's file and line.
Other calls are kept with the reason they could not be matched, and the answer lists those that might reach the endpoint.

Not read yet: clients registered by name or in another repo (such as a shared client package), paths built by helper
methods, and a section that holds URLs for several services.

### How far to trust a link

Impact, change and trace answers carry a confidence and the file a relationship was read from, where known.

| How an HTTP link was matched | Confidence |
|---|---|
| The URL names a Helm chart's own service (`service-name`) | certain |
| Several charts have that service name and the nearest was taken (`nearest-service-name`) | probable |
| A gateway path segment, or the host name, names the repo (`gateway-path`, `host-name`) | probable |
| Only the settings section name resembles the repo (`section-name`) | probable, and the weakest: an outside address can be tied to a similarly named repo |

A link that fits several repos has no target; impact on any of them says so and names the others. A client call is only
as certain as the link that picked its target, and probable if part of the base path had to be dropped to match. A shared
table is matched by name alone, so it is probable. For Service Bus, a link with both ends read from code is certain; one with an end
named only in configuration is probable. Impact, change and message contract answers say when the last scan ran and which
repos failed, and impact and change answers also count the URLs and client calls that could not be matched, so that
"nothing found" is not read as "safe". The commit that was scanned is not recorded yet, and the `find` tools and flow
traces do not carry these notes.

### Deployments inside a repo

A repo can deploy several things (for example an API pod, a worker pod and a seeder container). The scanner finds each one from its Dockerfile, Helm chart or Azure Functions `host.json`, and names it after its chart (or its folder). It records:

- **Platform**: `kubernetes` when there is a chart; `azure-container-instance` or `azure-container-app` when a pipeline that names the unit's folder runs `az container create` or `az containerapp`; `azure-function`; otherwise plain `container` (an image with no proof of where it runs).
- **Workload**: `service`, `worker`, `cronjob`, `job` (from the chart's kinds or the container restart policy) or `container`.
- **Which code it is built from**: the unit's project plus every project it references. Endpoints, database objects, Service Bus links and configured calls are attributed to the unit that owns the file they came from; shared projects count for every unit that uses them.

The repo page shows a Deployments table and, when there is more than one, a Mermaid diagram with one box per unit inside a box for the repo, coloured by platform. `catalogue_get_repo` returns the same units. Service Bus channel views are still per repo. Local-development images under `devtools`, `samples` and `examples` are ignored.

The repo diagram shows, per deployment, its callers, calls, Service Bus channels and data stores (SQL databases, Elasticsearch cluster and indexes, Cosmos account/database/container, Redis). Checkboxes above it switch each kind on or off. Two are off by default because they crowd the picture: SQL tables and stored procedures, and "Others on those topics", which adds the other repos on each channel. Each kind is capped at 12 nodes with a `+N more` node. Drag to pan, use the wheel or `+` and `−` to zoom, and `Fit` to see it all.

### Data stores beyond SQL Server

Besides tables and stored procedures, the scanner records Elasticsearch (the cluster, from config such as `ElasticInstanceNameFormat`, and index names from config and from `*-index` string literals in code that uses an Elastic client), Cosmos DB (account, database and container, from config and from `GetContainer("db", "container")` style calls) and Redis. A repo that references the NuGet package but names nothing readable is shown as `(elasticsearch client)`, `(cosmos client)` or `(redis client)`. Names built at run time stay as written (`acme-{0}-elastic`). They appear on the repo page, the Database page and in `catalogue_find_database_usage` with object types `elasticsearch`, `index`, `cosmosdb`, `cosmos-database`, `cosmos-container` and `redis`.

The repo page has a Deployment dropdown (and `catalogue_get_repo` a `unit` argument) that limits endpoints, data stores, bus links and calls to the code one deployment is built from.

## Web explorer and chat

The host also serves a Blazor Server UI at its root (for example `http://localhost:5180/`, which opens the Chat page; the repo list is at `/repos`):

- **Repos** (`/repos`): search and filter by hosting; click a repo for its detail page, with owners, recent contributors, a History section (merged work by ticket, and the other repos changed under each) and a diagram of what it connects to.
- **Service Bus** (`/bus`), **Database** (`/database`), **Endpoints** (`/endpoints`): filterable views of the same data the MCP tools return.
- **Scan** (`/scan`): start a rescan, watch progress (repos done, failures, elapsed) and cancel it. A scan replaces the stored catalogue only when it finishes, so a cancelled or failed scan keeps the previous one. Scheduled scans show up here too.
- **Chat** (`/`): an agent (Microsoft Agent Framework) over the model you choose (see below) that answers by calling this server's own MCP tools. Replies are Markdown (raw HTML is dropped, only http/https/mailto/relative links survive) and ` ```mermaid ` blocks are drawn once the reply finishes.

Chat settings (section `Chat`); the explorer works without them:

| Key | Meaning |
| --- | --- |
| `Chat:Provider` | `AzureOpenAI` (default), `OpenAI`, `OpenAICompatible` or `Anthropic`. See "Choosing the chat model" below |
| `Chat:Endpoint` | Azure OpenAI: the resource, for example `https://my-resource.openai.azure.com`. OpenAICompatible: the base URL, for example `http://localhost:11434/v1`. OpenAI and Anthropic: only to go through a gateway |
| `Chat:Deployment` | The model: the Azure OpenAI deployment name, or the model name for the others. It must support tool calling |
| `Chat:ApiKey` | Needed for `OpenAI` and `Anthropic`, optional for `OpenAICompatible`. Azure OpenAI without a key signs in with `DefaultAzureCredential`. Use user-secrets, the `Chat__ApiKey` environment variable or the Settings page, never a file in the repo |
| `Chat:Api` | `Responses` or `ChatCompletions` for the OpenAI providers. Blank: Responses for `AzureOpenAI` and `OpenAI` (reasoning models reject tools on chat completions), ChatCompletions for `OpenAICompatible` |
| `Chat:MaxOutputTokens` | Anthropic only: the most tokens Claude may write in one reply. Default 8192 |
| `AzureAdB2C:AgentClientId` | Optional. A second B2C app registration for MCP clients (public client, PKCE, no secret). Tokens issued to it are accepted on `/mcp`, and the discovery metadata asks clients to request its scope and `offline_access`. Blank means only the main client ID is accepted |
| `Chat:McpUrl` | MCP endpoint the agent calls. Must match the URL the host listens on (the Visual Studio profile uses port 5180, matching `Urls` in appsettings.json) |

### Choosing the chat model

| Provider | Set | Notes |
| --- | --- | --- |
| `AzureOpenAI` | `Chat:Endpoint`, `Chat:Deployment`, optional key | Uses the Responses API. Without a key it signs in with the app's managed identity |
| `OpenAI` | `Chat:Deployment` (model), `Chat:ApiKey` | Responses API |
| `OpenAICompatible` | `Chat:Endpoint` (base URL ending `/v1`), `Chat:Deployment` (model), optional key | Any server that speaks the OpenAI API: Ollama (`http://localhost:11434/v1`), LM Studio, vLLM, OpenRouter, Groq, Together, GitHub Models, Gemini's compatible endpoint, or a company gateway. Uses chat completions unless `Chat:Api` says otherwise |
| `Anthropic` | `Chat:Deployment` (for example `claude-sonnet-4-5`), `Chat:ApiKey` | The Anthropic Messages API. Set `Chat:Endpoint` only to go through a gateway |

Every answer comes from calling the catalogue's MCP tools (about 20), so the model must support tool calling and cope with several calls in a row. Small local models often do not. The provider is read when a question is asked, so a change on the Settings page applies at once.
Tested against stand-in servers that check the request each provider sends. Not yet tried against a live Anthropic account or a local model server.

Mermaid is loaded from a pinned jsDelivr URL with a subresource-integrity hash (`Components/App.razor`), so the browser needs internet access to draw diagrams; there is no vendored copy. Chat has been tested with a fake model and fake tools, not against a live Azure OpenAI deployment.

## Run it

```powershell
dotnet run --project src/Loom.Mcp.Host
```

Listens on `http://localhost:5180`. MCP endpoint `/mcp` (streamable HTTP), health check `/health`.
It scans at startup and then every `Catalogue:ScanIntervalHours` hours. A failed scan keeps the previous snapshot.

Add to an agent client as an HTTP MCP server at `http://localhost:5180/mcp`.

### Configuration (`appsettings.json`, section `Catalogue`)

| Key | Default | Meaning |
| --- | --- | --- |
| `Source` | `Local` | `Local` scans git clones under `LocalRoot`; `AzureDevOps` and `GitHub` read over REST, one zip per repo |
| `LocalRoot` | `repos` | folder holding the clones |
| `ServicePrefixes` | none | name prefixes your platform puts on repos and services (`acme` for `acme-billing-api`), separated by semicolons. They help tell your services from third-party ones and group repos into systems. Re-scan after changing |
| `TicketPrefixes` | none | ticket project keys to read from commit messages, separated by semicolons. Blank reads any |
| `DatabasePath` | `catalogue.db` | SQLite file (a snapshot: each scan replaces it) |
| `RunOnStartup` / `ScanIntervalHours` | `true` / `24` | scan schedule |
| `AzureDevOps:Organization` / `Project` | none | the part after `dev.azure.com/`, and the project whose repos are scanned |
| `AzureDevOps:Pat` | none | read-only Code PAT. Set the `AZURE_DEVOPS_PAT` environment variable. Never put it in a file |
| `AzureDevOps:Token` | none | Entra access token, used when no PAT is set. Environment variable `AZURE_DEVOPS_TOKEN` only |
| `AzureDevOps:MaxAttempts` / `RetryDelayMilliseconds` | `5` / `2000` | retry with backoff on network errors (DNS drop-outs, resets, timeouts) |
| `GitHub:Owner` | none | the organisation or user whose repos are scanned (archived and empty repos are skipped). Private repos of a user are included when the token is that user's own |
| `GitHub:Token` | none | token with read access to contents. The `GITHUB_TOKEN` environment variable works too. Never put it in a file |
| `GitHub:ApiUrl` | github.com | only for GitHub Enterprise Server, for example `https://git.example.com/api/v3` |

### Several sources

List sources under `Catalogue:Sources` to scan several places and link the repos across them, for example two Azure DevOps
projects, or a GitHub account and a folder of clones. When any are listed, `Catalogue:Source` is ignored.

```json
{
  "Catalogue": {
    "Sources": {
      "shop":     { "Type": "AzureDevOps", "Organization": "your-org", "Project": "shop" },
      "billing":  { "Type": "AzureDevOps", "Organization": "your-org", "Project": "billing" },
      "libs":     { "Type": "GitHub", "Owner": "your-account", "Credential": "GitHubMe" },
      "scratch":  { "Type": "Local", "Root": "C:\\src\\scratch" }
    }
  }
}
```

| Key | Applies to | Meaning |
| --- | --- | --- |
| `Type` | all | `Local`, `AzureDevOps` or `GitHub` |
| `Root` | Local | folder holding the clones; blank uses `Catalogue:LocalRoot` |
| `Organization`, `Project` | AzureDevOps | blank organisation uses `AzureDevOps:Organization` |
| `EnvironmentStages` | AzureDevOps | environment name to stage, added to `AzureDevOps:EnvironmentStages` |
| `Owner`, `ApiUrl` | GitHub | user or organisation; `ApiUrl` for GitHub Enterprise Server |
| `Credential` | AzureDevOps, GitHub | a name under `Catalogue:Credentials`, each with a `Pat` (Azure DevOps) or `Token`. Blank uses the shared `AzureDevOps` or `GitHub` settings below |

Supply a credential's secret through the environment (`Catalogue__Credentials__GitHubMe__Token`) or user-secrets, never a file.
The shared GitHub token is only sent to the shared `GitHub:ApiUrl`. Use letters and digits for ids, so environment variables
can name them.

- A repo name that two sources share is catalogued as `name@source` for both, and tools asked for the bare name answer with the two.
- A service URL that matches repos in several sources links to the one in the caller's own source, or is left unmatched.
- If any source cannot be listed, the scan fails and the previous catalogue is kept.
- The settings page does not edit these; it has its own sources and groups (see Groups below).
- Pipeline and promotion views read every Azure DevOps source. `AzureDevOps:Stages` is shared, so promotion order is the same
  across projects; a source can add its own `EnvironmentStages`. A project that cannot be read is named, and its repos show
  as unknown.

Azure DevOps credentials are tried in this order, and resolved again for every request:

1. `AzureDevOps:Pat` (`AZURE_DEVOPS_PAT`), sent as Basic auth.
2. `AzureDevOps:Token` (`AZURE_DEVOPS_TOKEN`), a fixed Entra token. It expires after about an hour.
3. `DefaultAzureCredential` (the default): the account signed in to Visual Studio, the Azure CLI or Azure PowerShell
   on a developer machine, or a managed or workload identity when deployed. It refreshes tokens itself, so long scans
   and the 24-hour schedule keep working with nothing to configure.

So to scan Azure DevOps from Visual Studio or a terminal where you are signed in, just set the source:

```powershell
$env:Catalogue__Source = "AzureDevOps"
dotnet run --project src/Loom.Mcp.Host
```

### Groups

Sources in one list are linked together. To keep estates apart, such as your own repos and other people's, add groups.
Each has its own sources, catalogue file, scan and MCP address, and nothing links across them.

The easiest way is **Settings**:

1. Under **Repository sources**, add each place repos come from: a GitHub account, Azure DevOps projects or a folder of
   clones, each with its own token if it needs one.
   **Test** beside a source says whether its token works and what it can see.
2. Under **Repository groups**, add a group and take all or ticked repos from one or more sources.
3. **Import and export** moves both as JSON. Tokens are never in it.

```json
{
  "sources": {
    "ACME": { "type": "GitHub", "owner": "acme" },
    "HOME": { "type": "Local", "root": "C:\\src\\home" }
  },
  "groups": {
    "fun": { "displayName": "Fun", "sources": { "ACME": { "repositories": [ "reports" ] }, "HOME": {} } }
  }
}
```

The same can be written in configuration, as `Catalogue:Connections` for the sources and a group source that names one with
`Connection`. A group can also spell its sources out in place:

```json
{
  "Catalogue": {
    "Groups": {
      "research": {
        "DisplayName": "Research",
        "Untrusted": true,
        "Sources": { "picked": { "Type": "GitHub", "Repositories": [ "owner/name" ] } }
      }
    }
  }
}
```

- One group is the **default**: it is served at `/mcp` and opened first. Choose it under **Repository groups**, or set
  `Catalogue:DefaultGroup` to its id. With none chosen it is the first one. Changing it needs no restart.
- The top-level `Source` settings describe a group only while there are no other groups. Top-level `Sources` stay a group
  called Default beside the others.
- A source added in Settings, or written under `Catalogue:Connections`, uses only its own token and API address. Without a
  token a GitHub source reads public repos, and an Azure DevOps source uses the app's managed identity.
- Each group is at `/mcp/{id}` and stored in `groups/{id}.db` beside it. Ids are letters and digits.
- Pick the group in the web UI from the header, or open `/?group={id}`. The chat uses the chosen group. The Scan page scans every group, or just the chosen one.
- A GitHub source can name single repos in place of an `Owner`: `"Repositories": [ "owner/name" ]`. Archived ones are
  scanned when named. Without a token only public repos are readable, and GitHub allows 60 requests an hour, about 30 repos.
- A repo that two sources offer, such as a GitHub repo you have also cloned, is listed once. They are matched by the
  clone's `origin` address, so a clone without one stays separate. The hosted default branch is scanned. Turn on
  **Use local branches** for the group (`"UseLocalBranches": true`) to scan the clone instead while it is on another
  branch, uncommitted changes included.
- Mark a group of other people's repos `"Untrusted": true`. No README briefs are made from it, and its MCP address tells
  clients the content is third-party. A README or comment can still try to steer an AI agent; this does not prevent that.
- A group can set `ServicePrefixes` and `Discovery:{plugin}:...` keys of its own. Credentials, pipeline stages and the scan
  schedule are shared.
- A change to a source or to a group's repositories applies at the next scan. Adding or removing a group, or changing its name or trust,
  applies after a restart. A group written in a configuration file or environment variable is shown on the settings page
  but can only be changed where it is written.
- Anyone who can sign in can read every group. Run a separate instance where that matters.
- Saved answers are not separated by group.

### Settings page

Most of the above can be set from **Settings** in the left menu instead of files or environment variables, so someone who
installs Loom does not need to know the configuration keys. It covers who the admin is, sign-in (B2C or any OpenID
Connect provider), repository sources and groups (local folders, Azure DevOps, GitHub) and the chat model (Azure OpenAI or OpenAI).

- **Storage.** Values go in the same SQLite file as the catalogue. Secrets are encrypted with ASP.NET Data Protection; the key ring is
  the `keys` folder beside the database, so both must be on the same persistent volume. They are write-only: the page shows whether a
  secret is set, never the value. If the key ring is lost the secrets count as unset and are asked for again.
- **Precedence.** Environment variables and App Service settings beat saved values, and the page shows those as locked.
  Saved values beat `appsettings`. So a deployment that already sets everything by environment variable is unchanged.
- **Restart.** Changes to sources, the default group, the chat model, admin email and the scan are used at once. Sign-in settings and `Chat:McpUrl` need a restart; the page says so and has a **Restart now** button (App Service and Docker start the app again by themselves).
- **Picking repositories** for a group lists what a source holds with its saved token, so a wrong token or owner shows up before the first scan.
- **Change history** records who changed which setting and when, never the value.
- Deployment and pipeline views (Promote, deployments) read Azure DevOps and say so when the source is something else.

**Who can open it.** Nominate the admin with `Setup:AdminEmail` (several addresses separated by semicolons). An email address proves nothing by
itself, so it only counts when the sign-in provider vouches for it: the user must be signed in and the provider must not mark the address
unverified. Before that, the page asks for a **setup token**, proof that you run the server:

1. First install: start Loom. It writes `Settings are not locked to an admin yet ... setup token: <token>` to the log (container log stream
   on App Service, console locally). The token changes on every start.
2. Open `/settings`, enter it, then set the admin email, the sign-in provider and turn sign-in on. It will not let you turn sign-in on without an admin email and provider settings, so you cannot lock everyone out by accident.
3. Restart. From then on only the signed-in admin opens the page, and the random token stops working.

Operators who want a way back in can set `LOOM_SETUP_TOKEN` (or `Setup:Token` from an environment variable or secret store). That token keeps working after setup, so treat it as a root password.
If sign-in is misconfigured and the app will not start, set `Auth__Enabled=false`: the site is then open, but settings stay behind the setup token, so you can fix them.

### Discovery plugins

Each extractor (the passes that learn facts from a repo) is a plugin with its own section on the Settings page, named
`Discovery: <name>`. Every plugin except the README reader has an **Enabled** switch, and some have options. Nothing changes until
someone edits them: with nothing saved every plugin runs exactly as before.

| Plugin (id) | Options |
|---|---|
| README (`readme`) | always on |
| Hosting and pipelines (`hosting`) | extra pipeline path patterns (regex), for example `(^|/)Jenkinsfile$`. GitHub Actions workflows are recognised without a setting |
| API endpoints (`api-endpoints`) | internal markers: the words that make a route internal (built in: `internal`) |
| Database access (`db-access`) | the prefix of database repos (built in: `db-`), extra schemas to ignore |
| Ownership (`ownership`) | extra CODEOWNERS locations |
| How to run it (`run-facts`) | extra README command prefixes (go, cargo, mvn...), extra config sections to ignore |
| Front-end config links (`frontend-config`) | extra config file name prefixes |
| Deployment units, App settings links, HTTP client calls, Data stores, Key Vault secrets, Service Bus / MassTransit | switch on or off (turn off Key Vault and Service Bus if you do not use them) |

Settings are keys such as `Discovery:hosting:Enabled` and `Discovery:db-access:OwnerRepoPrefix`, so they can also come from an environment variable.
Lists take one value per line, and patterns are checked when saved. The panel **Try a discovery plugin on a repository** runs
one plugin with its saved settings over one repo and shows the facts, so a pattern can be checked before a scan. A scan reads the settings once when it starts. After a
change the Scan page says the catalogue is out of date until the next scan.

Add a plugin by writing an `IDiscoveryPlugin` (an `IFactExtractor` plus an `ExtractorInfo` that names its options) in `Loom.Mcp.Core` and registering it in `Program.cs`. Its options then appear on the page by themselves.
Plugins live in this repo only; loading them from outside is not supported.

### Sign-in providers

`Auth:Provider` is `Oidc` (the default) for any OpenID Connect provider (Entra ID, Google, Okta, Auth0, Keycloak and so on), or `B2C` for
Azure AD B2C (see Deployment). For `Oidc` set `Oidc:Authority`, `Oidc:ClientId` and `Oidc:ClientSecret` (a web app registration whose redirect URI is
`https://<host>/signin-oidc`) and optionally `Oidc:Audience` (the audience bearer tokens for `/mcp` must carry; default the client ID).
Browsers use the code flow with PKCE. `/mcp` takes bearer tokens and the discovery metadata names your authority. `Auth:AllowedEmailDomains`
(for example `example.com;example.org`) limits who may use the site and `/mcp` for either provider. Sign-in through GitHub itself is not supported, because GitHub is not an OpenID Connect provider.
This path is covered by host tests but has not been run against a real provider.

## Build and test

```powershell
dotnet build Loom.Mcp.slnx
dotnet test tests/Loom.Mcp.Tests/Loom.Mcp.Tests.csproj
```

## Deployment

Loom is one container. `src/Loom.Mcp.Host/Dockerfile` copies the output of `dotnet publish`, so publish first:

```powershell
dotnet publish src/Loom.Mcp.Host -c Release
docker build -f src/Loom.Mcp.Host/Dockerfile -t <registry>/loom-mcp:<tag> .
```

Run it on any container host (Azure App Service, Container Apps, Kubernetes, a VM). `appsettings.Production.json` sets the container
defaults: listen on port 80, any host header, sign-in on, and the SQLite file at `/home/loom/catalogue.db`. Then configure it with
environment variables (`Section__Key`) or the Settings page.

Host requirements:

- **One instance only.** The catalogue is a local SQLite file, so do not scale out.
- **Persistent storage** for the folder that holds the database and its `keys` folder (on App Service, `WEBSITES_ENABLE_APP_SERVICE_STORAGE=true`), or saved settings, answers and README briefs are lost on every restart. The scan data is rebuilt on startup.
- **Web sockets on.** The chat page is Blazor Server.
- **Health check path** `/health`.
- **Outbound access** to your repository host and chat model. On Azure, a system-assigned identity works for Azure DevOps and Azure OpenAI (`DefaultAzureCredential`).

Production starts with sign-in on and no admin: set `Setup__AdminEmail` at once, or use the setup token from the log, as described under Settings page.

### Sign-in

`Auth:Provider` picks the provider: `Oidc` (the default, any OpenID Connect provider, see above) or `B2C` (Azure AD B2C). Any signed-in user may use Loom; set
`Auth:Permission` to also require a value in a claim (`Auth:PermissionClaim`, default `permissions`), and `Auth:AllowedEmailDomains` to limit email domains.
The host refuses to start with sign-in on and a setting missing.

- **Browser pages** use the sign-in cookie. Everything is behind it except `/health` and the sign-in and sign-out pages.
- **`/mcp`** needs a bearer token from the same provider, for this app's client ID (or `Oidc:Audience`). Without one it answers `401` with a `WWW-Authenticate` header that points at `/.well-known/oauth-protected-resource`, which names the authority and the scopes to request, so an MCP client can start sign-in itself. With B2C these include `offline_access`, so the client gets a refresh token and does not have to sign in again each time the access token expires. B2C does not offer dynamic client registration, so a client must be given the client ID. Tested with a real Azure AD B2C token from Claude Code; other providers are covered by host tests only.
- **The chat page** calls `/mcp` on this same host with a random key made at startup, which never leaves the process.

**Azure AD B2C** (`Auth:Provider` = `B2C`) needs `AzureAdB2C:Instance` (for example `https://contoso.b2clogin.com/`), `AzureAdB2C:Domain`, `AzureAdB2C:ClientId`
and the client secret: either `AzureAdB2C:ClientSecret`, or `AzureAdB2C:KeyVaultSecretName` with `KeyVault:Name` (Azure Key Vault, read at startup with
the app's identity, which needs `get` on secrets). `AzureAdB2C:AgentClientId` is an optional second registration (public client, PKCE) for MCP clients such as Claude Code or Cursor.

**Environment names.** A `{0}` in `AzureAdB2C:Instance`, `AzureAdB2C:Domain` or `KeyVault:NameFormat` is replaced by the environment name, taken from
`Loom:Environment`, or from the setting named by `Loom:EnvironmentKey`. It is only needed when a name uses `{0}`.

### Personal access tokens

For agents, scripts and CI that cannot take part in the provider's sign-in, a signed-in user can make a token on the **Access tokens** page (`/tokens`) and give it to the agent as a bearer token.

- A token looks like `loom_pat_...` (256 random bits). It is shown once. Only a SHA-256 hash and the first characters are stored, in the same SQLite file as the catalogue (table `AccessTokens`).
- It acts as its owner on `/mcp` only. It does not open the web pages, so a stolen token cannot make more tokens. It needs the same `Auth:AllowedEmailDomains` and `Auth:Permission` as a sign-in would, and its owner can revoke or delete it on the page, which shows each user only their own tokens. Revoking stops it working and keeps the record; deleting removes the record too.
- It expires after 30, 90 or 365 days (`Auth:PersonalTokenMaxDays` caps this, default 365). A user may hold 20 active tokens. The page shows when each was last used.
- `Auth:PersonalTokens` (default `true`) turns the feature off. Sign-in must be on, because a token is tied to the signed-in user's email address.
- Treat a token like a password: the catalogue names repos, endpoints, database objects and secret names. Revoke it if it leaks. The `loom_pat_` prefix lets secret scanners find it.

Use it from Claude Code:

```powershell
claude mcp add --transport http -s user loom https://<host>/mcp --header "Authorization: Bearer <token>"
```

Other clients take the same header, for example Cursor's `mcp.json` entry `"headers": { "Authorization": "Bearer <token>" }`.

### App registrations for Azure hosting

Loom needs up to two app registrations in your identity provider. Replace `<host>` with the host name of the deployed app (for example `my-loom.azurewebsites.net`).

**1. Web registration, for the browser pages and the chat.** Required.

1. Create an app registration (Azure AD B2C: *App registrations*, accounts in any identity provider; Entra ID: single tenant is usual).
2. Add a **Web** redirect URI `https://<host>/signin-oidc`. For local runs also add the exact URL you use, for example `https://localhost:5261/signin-oidc`.
   The host name must match the address people browse to.
3. Create a **client secret** and keep it for the next step. It can be rotated later.
4. Grant admin consent to `openid` and `offline_access` (B2C), or to `openid` and `profile` (Entra ID).
5. Give Loom the values:

   | Setting | B2C | Any OpenID Connect provider |
   |---|---|---|
   | Provider | `Auth__Provider=B2C` | `Auth__Provider=Oidc` |
   | Where the tenant is | `AzureAdB2C__Instance`, `AzureAdB2C__Domain`, `AzureAdB2C__SignUpSignInPolicyId` | `Oidc__Authority` (the issuer URL) |
   | Application (client) ID | `AzureAdB2C__ClientId` | `Oidc__ClientId` |
   | Secret | `AzureAdB2C__KeyVaultSecretName` with `KeyVault__Name`, or `AzureAdB2C__ClientSecret` | `Oidc__ClientSecret` |

   Keep the secret out of source control: an App Service setting, a Key Vault reference, or the Settings page. With Key Vault the web app's managed identity needs `get` on secrets.

**2. Agent registration, for MCP clients such as Claude Code and Cursor.** Needed only if people connect an MCP client to `/mcp`. Azure AD B2C cannot register clients
on the fly, so the client must be given a registration made in advance.

1. Create a second app registration. Under *Authentication*, add the platform **Mobile and desktop applications** (a public client) with the redirect URI
   `http://localhost:8765/callback` (pick any free port, and use it again below). B2C matches the port exactly. Turn on *Allow public client flows*. Create **no** client secret.
2. Grant admin consent to `openid` and `offline_access`.
3. If your B2C policy limits which applications may use it, allow the new client ID there.
4. Set `AzureAdB2C__AgentClientId` to its client ID and restart. Loom then accepts tokens issued to it on `/mcp`, and its discovery metadata names it as the scope to request.
   For `Oidc`, either register the MCP client in the provider and set `Oidc__Audience` to match, or use a provider that supports dynamic client registration.
5. Add the server in the client, naming the client ID and the same port. For Claude Code:

   ```powershell
   claude mcp add --transport http --client-id <agent client id> --callback-port 8765 -s user loom https://<host>/mcp
   ```

   Then choose *Authenticate* for `loom` in `/mcp` and sign in. The URL must end in `/mcp`: any other path returns the sign-in page, and the client reports an unexpected `text/html` content type.

**Checks.** `https://<host>/.well-known/oauth-protected-resource` should answer JSON that lists the agent client ID (or the web client ID when there is none) under `scopes_supported`, followed by `offline_access` for B2C.
An unauthenticated `POST https://<host>/mcp` should answer `401`. If sign-in completes but `/mcp` still answers `401`, raise the log level for `Microsoft.IdentityModel` to `Debug` and read the
`IDX` lines, which say whether the signature, lifetime, audience or issuer failed.

**Common errors.** `AADB2C90006` (redirect URI not registered): the redirect URI in the error is not in the registration; register that exact URI, or pin the client to a fixed port.
`does not support dynamic client registration`: the client was added without `--client-id`.

### Profiles

A profile is a settings file for one organisation: `profiles/<name>.json` next to the app, chosen with `Loom:Profile` (usually `Loom__Profile`).
It sits above `appsettings.json` and below environment variables, user secrets and the Settings page. `profiles/example.json` shows the shape:
copy it to `profiles/<name>.json` and set `Loom__Profile=<name>`. A missing profile stops the app starting. Keep a profile that holds your organisation's own values in a private repository, and point the build at its folder with `-p:LoomExtraProfilesDir=<folder>` (or a git-ignored `Directory.Build.local.props` that sets `LoomExtraProfilesDir`). Its `*.json` files are then copied next to `example.json` in the build and the published image.

## Limits to know about

- The `AzureDevOps` source has been run once against a large organisation (418 repos, 1 failure: a 404 on an
  apparently empty repo) with an Entra token, and the `DefaultAzureCredential` path was confirmed to authenticate.
  It has not been run with a PAT or left running across a scheduled rescan.
- `azure-container-app` detection is only tested on synthetic samples; it found none in all 418 repos, which may be correct.
- With sign-in off (the default for local runs) the endpoint is unauthenticated and binds to localhost. The catalogue describes internal architecture: put it
  behind authentication before exposing it beyond a developer machine.
- SQL detection ignores unqualified table names (`FROM Orders`), dynamic SQL built from variables, and ORMs.
- Local mode scans the files of whatever branch each clone has checked out. History and contributors come from the default branch.
- Reading contributors from Azure DevOps has only been tested against sample responses. It adds up to twenty requests per repo
  to a scan, and contributors' names, and commit subject lines, are visible to anyone who can use the app and reach the chat model when a question
  pulls them in.
- Change reports and message contracts are read from text, not compiled code: treat a finding, and the lack of one, as
  something to check.


## Helping newcomers

- **Chat**: opens first. Starter questions and follow-up buttons, an "Explain it for a newcomer / developer / expert" setting (remembered in the browser), names every repo as a link, shares an answer (Share link opens `/answer/{id}`) or downloads it as Markdown.
- **Repo page**: a plain-English role with its evidence, owners (from `CODEOWNERS`), recent contributors, README build and run commands, ports, config section names (never values), pipeline files and the SonarCloud project key, a "check before relying on this" list of gaps, and every source file is a link to the evidence in Azure DevOps. Service URLs that could not be matched say "not matched" instead of guessing.
- **Systems** (`/systems`): repos grouped by the first word of the name, a diagram of how systems connect, and one system's diagram. The grouping is a hint, not a boundary.
- **Impact and flow** (`/impact`): what is affected if a repo, table, topic, message type, endpoint or package changes, with owners, contributors and tests, and a hop-by-hop trace of a flow with a diagram.
<img width="884" height="191" alt="image" src="https://github.com/user-attachments/assets/6995063b-e72f-40de-b5db-72f2a68109a1" />

- **Changes** (`/changes`): each scan is compared with the one it replaces; added and removed repos, endpoints, database objects and links are kept for 90 days.
- **Gaps** (`/gaps`), **Compare** (`/compare`) and **Glossary** (`/glossary`).

<img width="813" height="150" alt="image" src="https://github.com/user-attachments/assets/d3fe224e-c351-4d81-a90d-873c7ee45f81" />


Everything here comes from static analysis; impact lists name repos the catalogue can see and say what it cannot (shared libraries, URLs built at run time).
Not done: reading Jira itself (ticket keys come from commit messages) and Confluence export (writing to an external system is a human decision).

## Key Vault secrets

The scanner records the Key Vault secret **names** a repo asks for. Values are never read or stored. Confidence is **certain** (a literal passed to `GetSecret`/`GetSecretAsync`, an `@Microsoft.KeyVault(...)` reference, the `SecretsFilter` of an `AzureKeyVault` pipeline task, an `az keyvault secret show --name` call, or a Helm CSI `objectName`), **probable** (a setting or property called `...SecretName` or `...KeySecret` whose value looks like a secret name: kebab-case with a hyphen, so a stray password in another property is never recorded) or **pattern** (the name has a placeholder such as `{0}` or `$(environment)`, kept as written). The vault is recorded only when the repo names exactly one. Test projects are ignored.
Names built entirely at run time cannot be found, and a secret that exists in a vault but is not referenced in any repo does not appear. See the **Secrets** page (`/secrets`), the section on each repo page, and `catalogue_find_secret_usage`.

## Pipeline status and promotion readiness

Multi-stage YAML pipelines record every deployment against an Azure DevOps **environment**. Loom reads those
records (live, cached for `PipelineCacheSeconds`, default 120) to show what is deployed in each stage, and to check a
promotion: the repo must have a successful deployment in the previous stage, and each dependency (services it calls,
publishers of messages it consumes, db-* repos owning tables it uses) must already run the same or a newer build in the
target stage. The verdict is `ready`, `blocked` or `check`. Dependencies are static analysis, so treat them as a strong hint.

<img width="980" height="149" alt="image" src="https://github.com/user-attachments/assets/0df9c14d-d1fc-4697-8eb0-7228a8064ea5" />


- **Read-only.** It never triggers, approves or retries a deployment.
- **Credential:** `AZURE_DEVOPS_PAT` (or `AZURE_DEVOPS_TOKEN`) needs read access to *Environments* and *Build*; a code-read PAT is not enough. Without it the tools return a plain `error`.
- **Options** (`Catalogue:AzureDevOps:`): `Stages` (default DEV, UAT, PROD, in promotion order), `EnvironmentStages` (map an environment name to a stage when it does not contain the stage name as a word), `DeploymentsPerEnvironment` (300), `PipelineCacheSeconds` (120).
- UI: a "Pipelines and stages" section on each repo page, and the **Promote** page.

## README briefs

After each scan the host asks the chat's Azure OpenAI deployment to write a brief (at most about 180 words: purpose, key parts, run and configure, dependencies) of every README of 2,000 characters or more. Briefs are stored in the `ReadmeBriefs` table against a hash of the README text, so they survive the catalogue being replaced and are written again only when the README changes. The full text stays in `Repos.ReadmeText`. A repo whose summary fails is skipped and retried at the next scan; until a brief exists, `catalogue_get_readme` returns the first 4,000 characters. With no chat configured no briefs are made.
