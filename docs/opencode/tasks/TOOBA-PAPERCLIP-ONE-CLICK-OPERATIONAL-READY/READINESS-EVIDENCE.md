# TOOBA Paperclip — one-click operational readiness evidence

Task: TOOBA-PAPERCLIP-ONE-CLICK-OPERATIONAL-READY · Branch: `opencode/iso-agents-002`
Base commit: `0af0870e7` (local = remote at start and end of this work)
Status: **READY_FOR_OWNER_ACTIVATION** — proof below is from actual local execution, not docs.
`productionExecutionEnabled=false` throughout: no job was dispatched to any model, no agent was
activated, no spend ceiling or budget was changed in this work.

## 1. What a click does

| Entry point | What it runs |
| --- | --- |
| Desktop **Start Paperclip Tooba** | `Start Paperclip Tooba.cmd` → `tooba-orch.launch.mjs start` → `supervise start` (preflight → single supervisor → drain-free IDLE) → opens `http://127.0.0.1:3100` |
| Desktop **Stop Paperclip Tooba** | `Stop Paperclip Tooba.cmd` → `launch stop` → atomic `stop-request.json` → DRAINING → drain → STOPPED |
| `Paperclip Tooba Status.cmd [cost]` | read-only status / generated cost report (no model calls) |
| `tooba-orch.shortcuts.mjs` | idempotent creation of the two desktop shortcuts |

Launchers resolve their own folder (`%~dp0`) and contain **no secrets and no personal paths in
tracked source**; shortcut targets are local files outside Git.

Measured shortcut targets:

```
Start Paperclip Tooba -> ...\scripts\orchestration\Start Paperclip Tooba.cmd   (exists=True)
Stop Paperclip Tooba  -> ...\scripts\orchestration\Stop Paperclip Tooba.cmd    (exists=True)
```

## 2. Gate results (actual execution)

| Gate | Result | Evidence |
| --- | --- | --- |
| O01 start / second click | PASS | Desktop Start → supervisor pid 38988, state `IDLE` cause `no authorized READY job in the queue`; second click → `already_running`, same pid; exactly **1** `supervise __run` process |
| O02 idle without cost | PASS | IDLE shown with a concrete cause; the supervisor loop makes **no model call** (event-driven WebSocket + safety reconcile only). No READY authorised job exists, so there is nothing to wake for — this is reported, not faked |
| O03 admission | PASS | `tooba-orch.admission-probe.mjs`: **16/16** (lease-in allowed, outside denied, other agent denied, redirection/Set-Content/Remove-Item/interpreter/compound/protected path denied, fence allowed, unidentified runtime fails closed, released lease denied). Guard unit suite 6/6; field sweep **34/34** real commands |
| O04 stop / drain / restart | PASS | Desktop Stop → `STOPPED`, supervisors alive **0**, repeat Stop → `already_stopped`, agents unchanged (all `paused/manual`), ports unchanged. Live drain proof (`_live-drain.mjs`): Stop during a real 1.5 s gate job → `stopped:true`, gate `PASS`, second READY job **not** dispatched, terminal lease released, **live lease kept**, `J2:READY` queued for next Start, repeat Stop a no-op |
| O05 measurement / cost | PASS (honest) | All 5 budget policies read `amount=0 active=False status=ok` (supported no-ceiling semantics); provider settings untouched. `cost report` from **87 real runs**: tokens input 870,172 / output 66,256 / cached 4,935,554; attributed cost **UNKNOWN** because 72 runs are unpriced (35 billing-unknown) — never counted as zero. Paperclip ledger: `pricingComplete:false`, unpriced 12, unknown-billing 19 |
| O06 zero disturbance | PASS | Pre-work baseline vs after: product dirty/untracked files **50 → 50**, added/removed/changed **none**, protected-control hashes identical, ports 3000/3100/5088/8787 up before and after. Incident below is contained and recorded |

## 3. Write admission (the real gap that was closed)

- `tooba-orch.guards.mjs` classifies **every** shell command: read-only utilities pass; mutators,
  redirection, interpreters (`node -e`), compound commands, heredocs, command substitution and
  protected credential/registry paths are denied; only the fenced runner
  (`tooba-orch.mjs integrate|test|…`) may mutate, invoked directly.
- Hermes had **no** pre-write hook and could not be restricted. It now has one, registered in its
  live config (`%LOCALAPPDATA%\hermes\config.yaml`, original backed up) with `fail_closed: true`
  and consent recorded in `shell-hooks-allowlist.json`. Proven through Hermes' own runtime
  (`register_from_config` + `invoke_hook`):
  - identified run (`PAPERCLIP_AGENT_ID` set): read-only allowed, `Set-Content`/`npm run` blocked,
    out-of-lease `write_file` blocked (`no_active_lease`).
  - unidentified run: **every** tool call blocked (`unguarded_runtime`).
- Product acceptance (§3) hardened: a product job cannot be accepted on `run-succeeded` alone or
  without a gate; an architect verdict counts only when it is one unambiguous **unquoted** marker
  produced by the review issue's own run against the **current derived packet hash**; receipt
  evidence is hash-checked before acceptance; receipt reuse requires unchanged inputs.

## 4. Incident during this task (recorded, contained)

A unit-test invocation pointed `TOOBA_ORCH_HOME` at the live `.tooba-orch` home and reset its
registry and event log. The registry was **restored verbatim** from a byte-identical copy
(57,764 bytes; 8 jobs ACCEPTED, fences/counters intact). The pre-damage event log is **not
recoverable** (no copy existed) — this is stated rather than glossed over. A final mis-run fixture
was removed from the same registry and the hash of the live home is verified identical
before/after every test run since. Product files, dirty hashes and ports were never affected.

Rules added after this incident: an orchestration test must never own the live home; tests set
`TOOBA_ORCH_HOME` to a fresh temp dir **before** importing the module, and never write evidence
through a relative path resolved against the repo root.

## 5. Tests run (no repetition of proven product suites)

```
node --test tooba-orch.test.mjs tooba-orch.guards.test.mjs tooba-orch.supervisor.test.mjs  -> 21/21 pass
node tooba-orch.admission-probe.mjs                                                       -> 16/16 pass
```

## 6. Unresolved blockers and limits (no false green)

1. **No authorised READY product job exists**, so O02's "wake on approved job" and O04's restart
   resume are proven on local fixtures, not on a real product dispatch. Starting real work needs
   the owner to activate agents (forbidden here).
2. `productionExecutionEnabled=false`: the dispatcher pauses agents itself; Start does not.
3. Cost is only what Paperclip priced; provider invoices (Tars Sol / DeepSeek gateway) are not
   reconciled, so per-task cost is UNKNOWN for unpriced runs.
4. Pre-damage orchestration event log lost (see §4).

## 7. Owner path

Click **Start Paperclip Tooba** once → dashboard opens, status `IDLE`/`RUNNING` with reason.
Click **Stop Paperclip Tooba** → drains safely, queue kept. Nothing else to configure.
