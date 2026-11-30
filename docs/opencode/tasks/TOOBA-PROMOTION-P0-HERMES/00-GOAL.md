# GOAL — TOOBA-PROMOTION-P0-HERMES

Native Hermes Agency Team Architecture & Design Campaign.

- Repository: https://github.com/mrnikiemami-code/Tooba
- Local workspace: `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002`
- Branch: `opencode/iso-agents-002` (pre-existing; no new branch, no new worktree)
- Reference commit named in the goal: `e97a5a8835abf3c3edd0a98dc31459ada61f0862`
- HEAD when the campaign started: `4d020cbfbaf85b1035c843ea609b7ddf51456008`

## Scope

Design (not implement) one composable Promotion engine in the existing `Promotion` module that can
express all P0 promotion patterns in [`02-PATTERN-CATALOG.md`](02-PATTERN-CATALOG.md), plus a
reviewable UX design preview and a validated OpenSpec change.

## Non-goals / forbidden by the goal

- No production implementation before owner design approval.
- No new Git branch, no new Git worktree, no OpenCode/Cursor runtime invocation.
- No change to Hermes delegation routing or model configuration.
- No database reset, unauthorized migration, or destructive operation.
- No parallel/duplicate design system; reuse `src/frontend/design-system`.
- No P1 execution.

## Terminal state

`STOP_FOR_DESIGN_APPROVAL` when the P0 design package is complete and independent review has run.
A genuine, evidence-backed blocker is the only other acceptable terminal state.
