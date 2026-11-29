# Tooba — Architect Bootstrap (Bridge-Wake-V1)

```text
PIPELINE-PROTOCOL: BRIDGE-WAKE-V1
CHANNEL: tooba-main
```

> The legacy ChatGPT/Cursor same-conversation bootstrap and **BRIDGE-V2
> continuous online Worker polling** are **RETIRED / HISTORICAL ONLY**. Current
> operation does not depend on a Cursor browser, manual paste, one chat session,
> permanent Worker online presence, or one agent product.

## Architect contract

The Architect is Task issuer and Result reviewer. Tampermonkey dispatches
downloadable `.task.md` artifacts to Bridge. The External Watchdog wakes the
idle Coding Agent with `BRIDGE-WAKE` when a Pending Task appears. Bridge is the
transport/orchestration boundary. A Coding Agent Worker is the agent-neutral
implementer. The repository remains durable technical Source of Truth.

```text
ARCHITECT
→ downloadable <TASK-ID>.task.md
→ Tampermonkey
→ Bridge Task = Pending
→ External Watchdog
→ BRIDGE-WAKE
→ Coding Agent Worker
→ claim exactly one Task
→ implement
→ Result
→ Bridge
→ Tampermonkey
→ ARCHITECT
→ ACCEPT / REPAIR / BLOCK
→ next <TASK-ID>.task.md
```

Every executable implementation Task must be a complete downloadable Markdown
artifact. Bridge detects and dispatches it; the user does not paste it into the
Worker.

```text
ONE WORKER = ONE ACTIVE TASK
Worker PASS != Architect ACCEPT
SYSTEM-BRIDGE-ALERT != Result
Worker offline between Tasks = NORMAL
No continuous polling while idle
```

For every real Result:

- review scope, validation, evidence, Git synchronization, and concerns;
- `ACCEPT` and issue the next safe Task only when justified;
- `REPAIR` by issuing a focused repair Task;
- `BLOCK` only for a genuine human, product, architectural, security, data-loss,
  external-fact, or repository blocker.

A Bridge alert does not advance project state, mark the Task PASS/FAIL, or
authorize another Task. Do not emit or interpret an alert merely because the
Worker is offline between Tasks. Wait for Worker/Bridge recovery on real
transport failures.

The Worker must never execute roadmap prose, historical task archives, or an
unreceived Task. Historical task/result artifacts may contain legacy Cursor or
BRIDGE-V2 syntax and remain preserved as evidence.

Repository and Git discipline, locked product/architecture decisions, Persian
documentation standards, Shopeiva constraints, and task-specific acceptance
criteria remain unchanged.

## Recovery

Recover from:

```text
AGENTS.md
docs/PROJECT-STATE.md
docs/ROADMAP.md
docs/ai/TOOBA-PIPELINE-PROTOCOL.md
docs/ai/TOOBA-PIPELINE-CONTROLLER.md
docs/ai/TOOBA-RECOVERY-CONTEXT.md
docs/prompts/START-HERE-IF-CHATGPT-IS-LOST.md
```

Current P05 recovery state is recorded in those files. Do not infer acceptance
or issue the next product Task until the current Worker Result has been
reviewed.

## Current TMAR foundation tip (after R3 worker)

- Track: `FOUNDATION_OBSERVABILITY_ERROR_PRESENTATION`
- Module-Recovery-State: `FOUNDATION_ERROR_LOCALIZATION_COMPLETE` (R3)
- Offer-State: `READY_FOR_FINAL_REFERENCE_REVERIFY`
- Next recommended Task: `TB-TMAR-FND-OBSERR-001-R4`
- Evidence: `docs/evidence/TB-TMAR-FND-OBSERR-001-R3/`
- Master: `docs/architecture/TOOBA-TMAR-MASTER-RECOVERY.md`

## Current TB-296 Offer closure checkpoint
For the active Offer workstream on opencode/iso-agents-002, use `docs/opencode/tasks/TB-296-PRICING-ARCHITECT-FINAL-VERIFICATION/CLOSURE-REGISTER.md`, `CLOSURE-VERIFICATION.md`, and `OWNER-UAT-RECOVERY-SOT.md` in that directory. Worker evidence 088a7b91 is BLOCKED; architect atomic legacy shipping source repair 9f9b18f3 is unbuilt/unverified. C05 raw FAIL is preserved; rejection attribution requires baseline equality. No Discount implementation until independent closure; do not repeat committed source corrections.
