# Loom: search-service

Declarations by the team that owns this repo. Loom reads only the `loom` block below; everything else in this file
is for people. Nothing here repeats what the scanner already detects (routes, topics, tables, deployment units).
Each entry is stored as `declared`, shown apart from `detected` facts, and reported in `catalogue_get_gaps` when the
code no longer backs it up.

```loom
version: 1

# Replaces the README-derived summary on the repo page.
purpose: >
  Supplier search API, plus the populator that keeps its Elasticsearch indexes current from change events and
  the console job that rebuilds them on a schedule.

# The root README still describes an older prototype: do not summarise or extract run commands from it.
readme: stale

# What a deployment unit is for, where the scanner can only see "container" or a generic workload.
units:
  - name: search-service
    role: one-off test seeding job
    note: Azure Container Instance started by the pipeline; not part of the live path.

# Links the scanner reports as "probable" or cannot see, confirmed by the team.
confirms:
  - kind: bus-publish
    unit: acme-search-service-populator-api
    message: SupplierDocumentsIndexedEvent
    topic: acme.search-service.events
    note: Published after confirmed Elasticsearch writes. Publish failure does not fail indexing.

# A configured URL the scanner could not match to a repo.
# Fill in the real value, then delete the comment markers.
# links:
#   - unit: acme-searchservice-api
#     url: <the unmatched URL from appsettings, as written>
#     repo: <repo name>

# Links that look real from config but are not used. Stops them being shown as calls.
# not-a-link:
#   - from: acme-searchservice-api
#     to: <repo name>
#     reason: <why>
```

## Notes for people

- The scanner already produces the routes, Service Bus subscriptions, data stores and diagram for this repo.
  Use `catalogue_get_repo search-service` rather than copying them here, where they would go stale.
- Add a declaration only when you know something the code cannot show: intent, a runtime-only link, a stale
  document, or a link the scanner cannot resolve.
