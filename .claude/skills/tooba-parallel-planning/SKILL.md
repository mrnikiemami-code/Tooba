---
name: tooba-parallel-planning
description: Shared context pack, Graphify orientation, dependency and lease planning for parallel Tooba work. Use when splitting an approved task across several workers.
---

# Tooba Parallel Planning

## Why this exists

Six workers do not share one conversation. Each Claude Code session has its own context, and there is no shared cache to rely on. What can be shared is **source-grounded knowledge**, produced once and referenced by everyone.

## The shared pack

Build one compact, versioned pack and store it once:

- Immutable pack id and hash.
- Issued requirement and acceptance ids.
- Baseline and candidate SHA.
- Actual module ownership and the relevant reference paths and symbols.
- Approved UI references and central components.
- Contracts, and the i18n/currency/RTL decisions already made.
- Current dependency edges between the slices.
- Forbidden changes, and the baseline debt that must stay untouched.

Each worker receives **only its own slice** plus pointers into the common pack. Never a full repository dump, never the raw logs of another worker.

## Orientation before searching

1. Refresh the graph serially, once, after source changes: `graphify update <path>` from the repository root.
2. Verify the targeted orientation with a short scoped query before any broad raw search.
3. Inspect only the affected source and reuse facts already recorded as stable.
4. Record the graph revision and the query actually run.

## Slicing rules

- A slice owns disjoint real paths and semantic resources. Two workers never share a mutable path prefix.
- Dependencies are real, not ceremonial. A worker waits only for a receipt it genuinely consumes.
- A slice must produce something bounded and testable. "Analyse the domain" is not a slice.
- A contract with no consumer is not a complete feature. Wire it or do not call it done.
- Shared surfaces (registry, lockfile, schema, central component) get one owner or are serialized.

## Leases

- A write lease names the exact files or path prefixes, never `res:repo` for a product-writing slice.
- A docs-only lease cannot dispatch product-writing work.
- Renew only for a verified live holder that is actually progressing.
- No automatic theft or regrant of another holder's lease.

## Progress and cost reporting

- Judge progress by scoped diff, executed gates and meaningful artifacts, not by log volume.
- Idle workers and an idle architect make zero model calls.
- Report elapsed wall time, active model time and cost per role where it is actually known. Unknown is never zero.

## Negative examples (do not do these)

- Six workers all given the same `res:repo` lease.
- Worker B blocked on Worker A's receipt because the plan was written serially out of habit.
- Pasting the whole repository into each worker's prompt.
- Reading every skill for every task.
