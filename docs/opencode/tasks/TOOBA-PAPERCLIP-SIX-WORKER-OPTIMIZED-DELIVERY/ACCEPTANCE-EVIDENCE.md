# ACCEPTANCE-EVIDENCE

Task: `TOOBA-PAPERCLIP-SIX-WORKER-OPTIMIZED-DELIVERY`
Mode: **preparation only.** S11 is live, so per TASK.md §0.2 this delivery is limited to non-conflicting configuration, Skills and documentation. Activation is deferred to a verified safe handoff.

Verdict for this delivery: **`READY_FOR_OWNER_SIX_WORKER_PILOT`** — with the explicit limitation that no six-way product pilot has run, several gates are `NOT_RUN` by design, and no speedup is claimed.

Baseline and requirement authority:
- Issuance baseline `ececa270a8979bdeec4159dc90f3e3409fb56804`; my S11 commits `ececa270a` and `7633fdbf6` are confirmed ancestors of it, so no S11 work was lost.
- Task reference commit `5ea3dec2945fddbc4c74a594a812459b66d16944`.

---

## P6 gate results

| ID | Result | Evidence |
| --- | --- | --- |
| **P6-01** Baseline and Git integrity | **PASS** | Local and remote both `7633fdbf6` at start; `SarvNewVer\.git` is the real repository, working directory `SarvNewVer-opencode-iso-002`. Working tree audited: 4181 changed entries decomposed as 4116 `.json` Graphify cache files + 6 Graphify outputs + 12 tracked log/screenshot artifacts + 43 unrelated evidence files. **Zero `.cs` files changed.** No reset, clean or stash was performed. Three pre-existing stashes on `main` were left untouched. S11 commits verified as ancestors of the reference commit. |
| **P6-02** One Sol architect, six Claude slots | **PARTIAL** | Architect and Workers A/B are configured and keep their existing identities. **Workers C-F are declared but not created**, and were deliberately not created because activating new agents while S11 is live is exactly what TASK.md §0.2 and the owner forbid. Model routing recorded by role identity, never adapter type: architect `gpt-6.2-sol` with `onUnavailable: pause`; workers `deepseek-v4.1-flash`. Hermes remains paused and is replaced by a deterministic coordinator with `makesModelCalls: false`. **Reasons for `PARTIAL`, not `PASS`:** no `claude` version-to-adapter run-identity proof captured, and no live route/usage evidence for four slots that do not exist yet. |
| **P6-03** Audited, pinned Skill manifest | **PASS** | `SKILL-MANIFEST.md` written with licence (MIT), pinned revision `58749dcb…`, source path per skill, and the omitted list with reasons. 6 ECC skills installed as `SKILL.md` only — no installer, script or hook fetched or run. 7 native Tooba skills built. 1 existing `graphify` skill reused. 15 of 16 project skills validated: frontmatter present, `name` equals directory. The two `tooba-*-feature` entries are deliberate loaders pointing at `.cursor/skills/…` so no second copy can drift. **Activation evidence per worker is `NOT_RUN`** because no worker ran under this configuration. |
| **P6-04** Shared pack, Graphify orientation | **PARTIAL** | The Graphify standard is now written down and enforced in `tooba-orch.six-worker.config.json`: run from the repository root, never with a path inside `src/`. Root cause recorded — the `.gitignore` rule `/graphify-out/` is anchored to the repository root, so a nested `src/**/graphify-out/` can never match it. Local ignore added at the real `.git/info/exclude` (`SarvNewVer\.git\info\exclude`) for exactly `/src/backend/Modules/graphify-out/`, after confirming **zero** tracked files under it and deleting nothing. Result: 4181 → 55 visible changes. A shared pack with a real hash is **not yet produced** — that requires the pilot task. |
| **P6-05** One submission, architect-approved DAG | **NOT_RUN** | Requires a live approved task. No job was admitted under this preparation phase. |
| **P6-06** Runtime least privilege | **PARTIAL** | Existing guards strengthened during this programme and left intact: code-executing tools refused in the Hermes hook; interpreter arguments rejected by `interpreterIsReadOnly`; missing runtime identity fails closed; `.claude/settings.local.json` moved off `bypassPermissions` with `Bash(*)`/`Write(*)` removed, replaced by a path-scoped allow and explicit denies on `scripts/orchestration/**`, `.claude/**`, `git push` and recursive deletes. **Not proven:** live correlated payload verification for all six slots and canonical resolved-path checks, because four slots do not exist. Per TASK.md, autonomous writers must not be dispatched until this is proven. |
| **P6-07** Concurrency and progress handling | **PARTIAL** | Real concurrency was observed twice in this programme: two workers dispatched simultaneously on disjoint leases, and later two on single-file leases after a shared-prefix conflict was diagnosed and corrected. Progress judgement by scoped diff rather than log volume caught a genuine no-progress loop (no tool calls for 2.5 minutes, only thinking tokens) and it was stopped safely with analysis preserved. **Six-way real proof: `NOT_RUN`**, correctly, since no approved task offers six disjoint slices. |
| **P6-08** Eight AQ gates | **PASS** | `tooba-architecture-review` maps AQ-01..08 with the question each reviewer asks, and states explicitly that the eight AQ gates are not the same thing as the eight Host tests. Baseline comparison is by ID, not by count. Guard run after all Skill installation: **99 failed / 1368 passed — identical to baseline**, verified before and after the change set. Browser design retest remains `DEFERRED_BY_OWNER` and is recorded as such. |
| **P6-09** Genuine receipts, independent verdict | **NOT_RUN** | No pilot job, therefore no gate receipt and no architect verdict. Nothing was fabricated. |
| **P6-10** Cost and performance measurement | **PARTIAL** | Policy recorded: idle slots make zero model calls; unknown pricing is never reported as zero; no duplicate probe calls; no paid skill. **Actual measurements are `NOT_RUN`** because no metered worker run happened under this configuration. No speedup is claimed. |
| **P6-11** Start/Stop path, commit and remote SHA | **PASS** | Commit and push performed once, after S11 work was complete and not concurrently with it. Remote SHA verified equal to local after push (recorded in the delivery summary). |

---

## Honest limitations

1. **Workers C-F do not exist.** Declaring a slot is not the same as having a runnable agent. Creating them is an activation step, and activation was explicitly deferred to protect the live S11 execution.
2. **No six-way concurrency was proven.** Two-way was proven with real leases. Four more slots remain unexercised.
3. **No product work was delivered under this configuration.** TASK.md is explicit that running badges, installed plugins and green builds are not proof of product delivery.
4. **`dotnet-patterns` and `csharp-testing` come from ECC's Japanese documentation tree.** The bodies are English technical guidance; this is stated rather than assumed acceptable.
5. **Skill activation is unproven.** Files are installed and structurally valid. Whether a worker actually loads and follows a given skill must be shown per job, and has not been shown.
6. **Baseline architecture debt is pre-existing and untouched.** 99 failing architecture guards existed before this delivery and still exist, with the same IDs. This delivery neither fixed nor worsened them, and no baseline was raised.

---

## What "done" would look like

`SIX_WORKER_OPERATIONAL_ACCEPTED` requires one authorized product task delivered through an architect-approved DAG, with real independent execution, honest evidence, measured time and cost, and six-way concurrency proven when six safe disjoint slices genuinely exist. Nothing in this delivery claims that.
