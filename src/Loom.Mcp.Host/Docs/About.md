# About Loom MCP

Loom MCP is a map of how our repositories fit together. It reads the code, works out what each repo does and what it
connects to, and lets people and AI agents ask about the whole estate instead of one repo at a time.

## What problem it solves

No one can hold every service in their head. Questions such as *"what calls this API?"*, *"who writes to this table?"*,
*"what breaks if I change this message?"* or *"can I promote this to production yet?"* normally mean searching many repos by
hand. Loom MCP answers them in seconds, with the evidence one click away.

## How it works

1. **Scan.** It reads every repo (from local clones or straight from Azure DevOps) on a schedule or on demand.
2. **Extract.** Static analysis finds facts: what each repo hosts and deploys, its endpoints, the databases, tables and
   stored procedures it touches, the Service Bus topics it publishes and consumes, and the services it is configured to call.
3. **Link.** Facts from different repos are joined: a URL in one repo's settings is matched to the repo that serves it,
   and a topic one repo publishes is matched to the repos that consume it. A link that cannot be proven is left
   unmatched, or labelled *probable*, never guessed.
4. **Store.** Everything goes into a local SQLite file. Long READMEs also get a short AI-written brief, so agents do not
   have to read them in full.
5. **Serve.** The same data is offered three ways: this web explorer, an AI chat, and the MCP tools for other agents.

## Three ways to use it

| Way | Good for |
| --- | --- |
| **Chat** | Asking in plain English. The assistant looks facts up in the catalogue, cites the repos it used and draws diagrams. |
| **Explorer** | Browsing: repos, systems, endpoints, database objects, Service Bus channels, changes between scans and pipeline status. |
| **MCP tools** | Giving your own AI agent or coding assistant the same knowledge. See *MCP documentation* in the menu. |

## What you can find out

- What a repo is for, who owns it, how it is hosted and what it deploys.
- Which services call it, and which it calls.
- Which repos share a table, a stored procedure, a topic or a message type.
- Which Key Vault secret names a repo asks for, and which repos would be affected if one were rotated (names only, never values).
- What is affected if something changes (**Impact**), and how a flow runs hop by hop.
- What is deployed in each stage (DEV, UAT, PROD and so on, set by `Catalogue:AzureDevOps:Stages`), and what must be promoted first (**Promote**).
- What changed since the previous scan, and where the catalogue probably knows less than it should (**Gaps**).

## How far to trust it

Loom MCP reads code; it does not watch the running system. So:

- It sees what is written in repos and configuration. It cannot see URLs built at run time, dynamic SQL, shared
  libraries that hide a call, or anything that is configured outside the repos.
- *Probable* means the evidence points one way but is not proof.
- A repo with little data may simply not use the patterns the scanner looks for. The **Gaps** page lists those.
- Every fact links back to the source file it came from, so you can check it.

Treat it as a very well-read colleague who has not run the code: fast, usually right, and worth a second look before
you act on something important.

## Read-only by design

Loom MCP never changes a repo, a database, a pipeline or a deployment. Pipeline status is read live from Azure DevOps;
promotion readiness only reports what is ready and never starts a deployment.

## Where next

- New to the estate? Start with **Systems**, then open a repo and read its role and gaps.
- Not sure of a word? The **Glossary** explains them.
- Connecting an agent? Read **MCP documentation**.
