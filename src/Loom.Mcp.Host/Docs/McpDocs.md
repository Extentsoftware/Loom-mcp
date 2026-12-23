# Loom MCP: technical documentation

Loom MCP is a [Model Context Protocol](https://modelcontextprotocol.io) server. It exposes what the scanner learned
about the repositories as read-only tools that an AI agent can call.

## Connecting

| Setting | Value |
| --- | --- |
| Transport | Streamable HTTP |
| Endpoint | `{MCP_URL}` |
| Health check | `{HEALTH_URL}` returns `{"status":"ok"}` |
| Authentication | None. The host binds to localhost; put it behind authentication before exposing it more widely. |
| Server name | `Loom MCP` |

Add it to a client as an HTTP MCP server. For example, with Claude Code:

```powershell
claude mcp add --transport http loom {MCP_URL}
```

Or in a client that reads a JSON configuration:

```json
{
  "mcpServers": {
    "loom": { "type": "http", "url": "{MCP_URL}" }
  }
}
```

The in-app chat uses the same endpoint (setting `Chat:McpUrl`), so anything it can answer an agent can too.

## Conventions

- **Read-only.** No tool changes a repo, a database, a pipeline or a deployment.
- **Names.** Every tool starts with `catalogue_`. The prefix is kept from the project's earlier name so existing clients keep working.
- **Arguments.** Repo names are exact (for example `billing-api`); use `catalogue_search` when unsure. Optional arguments may be omitted.
- **Results.** Each call returns one JSON document. Property names are camelCase.
- **Errors.** An unknown repo or a bad argument returns a tool error whose message says how to recover, for example which tool to use to find the name.
- **Provenance.** Facts carry the file they came from. Links that could not be proven are either absent or labelled *probable* (`probablePublishers`); do not present them as certain.
- **Static analysis.** The data comes from reading code and configuration, not from the running system. Say so when it matters.

## Compact results

Results are sized for an agent's context. Where a list could be very long, the tool returns the most useful part and says what was left out, so you can ask for more.

| Tool | Default | How to get more |
| --- | --- | --- |
| `catalogue_get_repo` | Compact: endpoints capped at 10 (external first), database objects at 8 (most used first), bus links at 10, meta at 12; hosting evidence left out. A `note` lists what is missing. | `full=true`, or `catalogue_find_endpoints` / `catalogue_find_database_usage` |
| `catalogue_get_readme` | READMEs of 2,000 characters or more come back as an AI-written brief (`kind: "brief"`); shorter ones come back whole (`kind: "full"`). Until a brief exists the first 4,000 characters are returned (`kind: "truncated"`). | `full=true` |
| `catalogue_get_dependencies` | Callers with a one-line summary each; the 6 busiest Service Bus channels (`busChannelsOmitted` counts the rest); shared database objects counted per repo for the top 15 repos. | `topBusChannels`, `topSharedRepos`, `allDatabaseObjects` |
| `catalogue_list_repos` | With no filter, only repo names. With `text` or `hosting`, summaries and counts. | pass a filter |

## Which tool for which question

| Question | Start with |
| --- | --- |
| Which repo is it? | `catalogue_search`, then `catalogue_get_repo` |
| What does this repo do and how is it run? | `catalogue_get_repo`, then `catalogue_get_readme` |
| Who calls it, whom does it call? | `catalogue_get_dependencies` |
| What breaks if I change X? | `catalogue_get_impact` (kind: repo, table, topic, message or endpoint) |
| How does a flow run end to end? | `catalogue_trace_flow` |
| Who uses this table or procedure? | `catalogue_find_database_usage` |
| Who publishes or consumes this topic or message? | `catalogue_get_servicebus_map` |
| What is deployed where, can I promote? | `catalogue_get_pipeline_status`, `catalogue_get_promotion_readiness` |
| Who uses this Key Vault secret? Which secrets does a repo use? | `catalogue_find_secret_usage` |
| How do two repos differ? | `catalogue_compare_repos` |
| What changed, what is missing? | `catalogue_get_recent_changes`, `catalogue_get_gaps` |
| How fresh is the data? | `catalogue_get_scan_status` |

## Tips for agent authors

- Keep calls few. `catalogue_get_dependencies` already names each caller with a summary; do not open every caller.
- Prefer `catalogue_search` to find a repo. Do not list all repos to confirm a name.
- Stay on the repo the user named unless the question is about others.
- Read the `note` fields: they say when a list was capped and how to see the rest.
- Tell the reader when an answer rests on a *probable* link or on a repo the catalogue flags in `catalogue_get_gaps`.

## Data and freshness

The catalogue is rebuilt by a scan at startup and then on a schedule (`Catalogue:ScanIntervalHours`, default 24), and on demand from the **Scan** page. A scan replaces the stored data only when it finishes, so a failed or cancelled scan keeps the previous snapshot. `catalogue_get_scan_status` reports the last scan and any repos that failed. Pipeline status is read live from Azure DevOps and cached briefly (`PipelineCacheSeconds`, default 120).

README briefs are written after each scan by the chat's Azure OpenAI deployment, stored against a hash of the README text, and written again only when the README changes. With no chat configured no briefs are made and the tools fall back to the first 4,000 characters.

## Tool reference

The reference below is generated from the running server, so it always matches what clients see.

{TOOL_REFERENCE}
