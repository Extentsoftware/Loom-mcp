# About Loom MCP

Loom MCP is a map of how our repositories fit together. It reads their code, configuration and commit history, works out
what each repo does and what it connects to, and lets people and AI agents ask about the whole estate instead of one repo
at a time.

It helps with questions that would otherwise mean opening many repos by hand:

- *What calls this API? Who writes to this table?*
- *What breaks if I change this message?*
- *Can I promote this to production yet?*
- *What has changed here lately, and what changed with it?*

It only reads. It never changes a repo, a database, a pipeline or a deployment.

## Start here

| If you are… | Do this first |
| --- | --- |
| New to the estate | Open [Systems](systems) to see how repos group and connect, then open a repo and read its role and gaps |
| About to change something | Open [Impact](impact), or give your change to an agent (see *Check a change before you make it* below) |
| Releasing | Open [Promote](promote) to see what must be deployed first |
| Looking for one fact | Ask the [Chat](chat), or use the Explorer pages in the menu |
| Connecting your own AI agent | Read the [MCP documentation](docs) |

## How it works

```mermaid
flowchart LR
    repos["Your repos<br/>Azure DevOps, GitHub, local clones"] --> scan["Scan and extract facts"]
    scan --> link["Link facts across repos"]
    link --> store[("Catalogue")]
    store --> chat["Chat"]
    store --> explorer["Explorer"]
    store --> mcp["MCP tools for AI agents"]
    pipelines["Azure DevOps pipelines"] -. read live .-> explorer
    pipelines -. read live .-> mcp
```

1. **Scan.** Every repo is read at startup, on a schedule (daily unless changed) and whenever someone presses
   [Start scan](scan). A scan replaces the catalogue only when it finishes, so a failed one keeps the previous data.
2. **Extract.** The code is read, never run. Each scan records what it finds in each repo.
3. **Link.** Facts from different repos are joined. A URL in one repo's settings is matched to the repo that serves it, and
   a topic one repo publishes is matched to the repos that consume it. A link that cannot be proven is left unmatched or
   labelled *probable*, never guessed.
4. **Serve.** The same catalogue answers the chat, the web pages and the MCP tools.

## What it looks at

| It reads | To learn |
| --- | --- |
| README and `CODEOWNERS` | What the repo is for and who owns it. Long READMEs also get a short AI-written brief, where a chat model is configured |
| Dockerfiles, Helm charts, Kubernetes, pipeline and infrastructure files | How it is hosted and what it deploys, including repos that deploy several things |
| Controllers, minimal APIs and HTTP-triggered Functions | The endpoints it exposes, and whether each is external or internal |
| Settings files and `HttpClient` classes | Which services it calls |
| SQL, migrations and data-store settings | SQL tables and stored procedures, Elasticsearch, Cosmos DB and Redis |
| Service Bus settings and messaging code | What it publishes and consumes, and the fields of each message |
| Key Vault references | The **names** of the secrets it asks for. Values are never read |
| Package files | NuGet, npm and Python packages, and which repos build the NuGet packages others use |
| PlatformIO files | Embedded firmware: board, framework and libraries |
| Commits on the default branch | Recent contributors, and a history of changes by ticket |

Endpoint, call and message detection is written for .NET. Other code is still listed, with less known about it.

## What you can do

### Understand a repo

Open it from [Repos](repos). Its page shows what it is for, who to ask, how to build and run it, what it deploys, what it
connects to (as a diagram you can pan and zoom) and where the catalogue is probably missing something.

### Find who uses something

| Looking for | Page |
| --- | --- |
| The repo that serves a route | [Endpoints](endpoints) |
| Who reads or writes a table or procedure | [Database](database) |
| Who publishes or consumes a topic or message | [Service Bus](bus) |
| Who asks for a secret, before you rotate it | [Secrets](secrets) |
| Who uses a package, and who is behind | [Packages](packages) |
| What two repos share | [Compare](compare) |

### Check a change before you make it

[Impact](impact) lists what is affected if a repo, table, topic, message, endpoint or package changes, and traces a flow hop
by hop. An agent or the chat can also read a `git diff` and report the routes, message fields, tables and settings it
touches, who depends on each, a rollout order and the tests to run.

### Plan a release

[Promote](promote) shows what is deployed in each stage (DEV, UAT and PROD by default) and what must be promoted first. It
is read live from Azure DevOps and never starts a deployment.

### Look back

Each repo page has a **History** section: the work merged in the last 12 months, grouped by the ticket key in the commit
messages, with the other repos changed under the same ticket.

- Only work that reached the default branch counts.
- Sharing a ticket does not mean one repo depends on another. A ticket marked **broad** covers five or more repos, and is
  often the same change made in each.
- Loom does not read Jira. A commit that names no ticket is counted, but not grouped.

[Changes](changes) is different: it shows what the *catalogue* found added or removed between scans.

### Keep an eye on the estate

The [Dashboard](dashboard) has four pages drawn from the last scan:

- **Morning briefing**: the headline counts and where to start.
- **State at a glance**: one square for every repo, the most called repos and the most shared tables.
- **Activity and risk**: where merged commits are happening, and repos that 5 or more others call that also carry a warning sign. There is no risk score. A repo that a tool commits to can be left out of this page and the next, on [Settings](settings).
- **Who is on what**: a 3D map of systems and the people with merged commits in them in the last 30 days. Drag to rotate, or click a person or a system. A system is the first word of a repo name, so it is a likely grouping rather than a proven one.

[Dashboard details](dashboard/details) holds the full lists. [Gaps](gaps) lists where the catalogue probably knows less than it should.

## Examples

Repo and ticket names here are made up.

| Ask the chat or your agent | What comes back |
| --- | --- |
| *What does billing-api do, and who calls it?* | Its purpose, the services that call it and the settings that show it |
| *What breaks if I rename the InvoiceRaised message?* | The publishers and consumers, and where their copies of the message differ |
| *Which repos use the table billing.Invoices?* | Each repo that reads, writes or owns it |
| *Can I promote billing-api to UAT?* | Ready, blocked or check, with what has to go first |
| *What changed in billing-api this month?* | Merged work by ticket, with the other repos changed under each |
| *Which repos changed under ABC-123?* | Every repo and commit under that ticket |

### A worked example

You need to change how invoices are raised in `billing-api`.

1. Open `billing-api` from [Repos](repos). Read its role, then **Check before relying on this page**.
2. Look at its connections diagram to see who calls it and what it publishes.
3. In [Impact](impact), choose the message type you plan to change. Note any consumer marked *probable* and check it in code.
4. Read **History** on the repo page. An earlier ticket that touched the same repos shows who did it and where else they had to go.
5. Make the change, then ask your agent to analyse the `git diff` for a rollout order.

## Three ways to use it

| Way | Good for |
| --- | --- |
| [Chat](chat) | Asking in plain English. It looks facts up in the catalogue, links the repos it names and draws diagrams. Choose how much it should assume you know, and share or download an answer |
| Explorer | Browsing: the pages listed above |
| MCP tools | Giving your own AI agent or coding assistant the same knowledge. Make a token on [Access tokens](tokens) if it cannot sign in |

## How far to trust it

Loom MCP reads code; it does not watch the running system.

- **It can miss things:** URLs built at run time, dynamic SQL, calls hidden inside shared libraries, and anything
  configured outside the repos.
- **Probable means probable.** The evidence points one way but is not proof. A shared table, for instance, is matched by
  name alone.
- **"Nothing found" is not "safe".** A repo may use patterns the scanner does not read. Check [Gaps](gaps) and the date of
  the last scan.
- **Check the source.** Most facts link to the file they were read from.

Treat it as a well-read colleague who has not run the code: fast, usually right, and worth a second look before you act on
something important.

Not sure of a word? See the [Glossary](glossary).
