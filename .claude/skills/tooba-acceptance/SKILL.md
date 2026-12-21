---
name: tooba-acceptance
description: Requirement-to-evidence mapping for Tooba deliveries. Use when deciding whether a job is actually complete and what receipt to accept.
---

# Tooba Acceptance

A feature is complete when it produces real behaviour that the owner asked for, and that behaviour is evidenced by a receipt tied to the current candidate. It is not complete because a run succeeded, a gate name exists, a marker string is present, a port answers, or the solution builds.

## The matrix

For each requirement ID the owner issued, record:

| Requirement | Behaviour claimed | Evidence (command + receipt + exit) | Result |
| --- | --- | --- | --- |

`Result` is exactly one of `PASS`, `FAIL`, `NOT_RUN`, `BLOCKED`, `NOT_APPLICABLE`. Nothing else is valid.

## Rules

- Persistence claims require a real read-back, not an insert that returned without error.
- Money, stock, authority and concurrency claims require the approved negative and boundary cases.
- A receipt is bound to the candidate. Any relevant change after it makes the receipt stale; it cannot be reused.
- Identical gates are deduplicated by exact command plus input closure, including added and deleted files.
- One final integrated build, once the candidate is frozen. No build on a tree with mixed live edits.
- Repairs found during acceptance are consolidated into the same authorized task. Requirements are never deleted to make the matrix green.

## Evidence a worker must return

The filled matrix. Every `PASS` names the command actually run and the receipt id. Every gap is `NOT_RUN` or `BLOCKED` with the reason, never a silent pass.

## Negative examples (do not do these)

- "Build succeeded" listed as functional acceptance.
- Reusing yesterday's receipt after changing the handler.
- Declaring a UI verified when the browser check was deferred.
- A matrix where every row says PASS but no command is named.
