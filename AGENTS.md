# AGENTS.md — Loom MCP

> Standards inherited from the workspace root `AGENTS.md` and your team's agent standards.
> This file holds only what is specific to **Loom MCP**.

## Overview

A repo-catalogue MCP server (.NET 10). `Loom.Mcp.Core` holds the model, the static-analysis extractors and the
cross-repo analysis (no I/O beyond `IRepoFiles`). `Loom.Mcp.Host` holds the repo sources, the SQLite store, the
scan schedule and the MCP tools. See `README.md` for what it extracts and the tool list.

## Build & test

```bash
dotnet build Loom.Mcp.slnx
dotnet test tests/Loom.Mcp.Tests/Loom.Mcp.Tests.csproj
dotnet run --project src/Loom.Mcp.Host
```

## Conventions

- Dapper only; Entity Framework and mapping libraries are banned. Mapping is explicit methods in `Persistence/Mapping`.
- A query with computed columns (`MIN`, `COUNT`, `COALESCE`, `UNION` literals) is read with `QueryRows` and mapped
  through `RowReader`. Typed Dapper binding throws on those when zero rows come back (SQLite reports no column type).
- One class per file. File-scoped namespaces. Regexes are `[GeneratedRegex]` on a `partial` class.
- Logging uses `[LoggerMessage]` source generation (CA1848 is an error here).
- An extractor only adds facts and never throws on odd input. Add a test with a real-world snippet for each rule.
- A link or fact that cannot be proven is omitted or labelled "probable", never guessed.
- Tests use a real temporary SQLite file, not mocks. Test names use underscores (CA1707 is silenced for tests).
- Never write the Azure DevOps PAT to a file; it comes from `AZURE_DEVOPS_PAT`.
