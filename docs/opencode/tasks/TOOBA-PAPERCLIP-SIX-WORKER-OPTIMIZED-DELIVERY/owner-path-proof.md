# Owner path — live proof

This file exists to prove the Desktop owner path end to end, not to describe it.

Written: 2026-12-21, by a direct owner write in Desktop.
Branch: `opencode/iso-agents-002`.

## What was broken

Desktop's bundled CLI (`Claude-3p\claude-code\2.1.237`) runs with no `PAPERCLIP_AGENT_ID`.
The Claude PreToolUse hook treated that as `unguarded_runtime` and returned exit 2, so **every**
owner edit in Desktop was refused. S11 could not continue from Desktop.

## What now happens

An owner write is admitted only through an explicitly recorded, path-scoped, expiring grant:

```
node scripts/orchestration/tooba-orch.mjs owner grant --paths <dir> --ttl 120
```

The grant is a file at `.tooba-orch/owner-grant.json` (gitignored). It carries:

- `ownerId` derived from the machine account, never chosen by the calling session
- `resources` normalised to the same canonical `path:` form the worker leases use
- `expiresAt`, so the window closes on its own
- `revokedAt`, so the owner can close it immediately
- the `branch` and `head` it was issued against

## What it still refuses

| Attempt | Result |
| --- | --- |
| Write outside the granted scope | refused, `owner_path_outside_grant` |
| `../` traversal out of the scope | refused |
| Batched edit with one out-of-scope target | whole batch refused |
| Mutating shell (`rm`, `git push`) | refused on the owner path too |
| `execute_code` and friends | refused |
| A worker identity reaching for the owner grant | refused; the worker stays bound to its own lease |
| An unidentified agent with no grant | refused, `owner_grant_missing` |
| Expired, revoked, or malformed grant | refused with a distinct reason each |

The worker guard is untouched. A Paperclip run that carries `PAPERCLIP_AGENT_ID` still goes
through `guardDecision` and its own lease. The owner path is a separate, narrower branch.
