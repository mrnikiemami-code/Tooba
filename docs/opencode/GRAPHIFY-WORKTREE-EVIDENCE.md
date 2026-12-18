# Graphify Activation & Verification Evidence — Tooba Worktree

- **Worktree**: `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002` (`opencode/iso-agents-002`)
- **Graphify CLI**: `graphify` on `PATH` (`graphifyy 0.9.123`, installed as a `uv` tool)
- **Extraction Mode**: Offline AST-only (`GRAPHIFY_BACKEND=none`, `graphify extract . --code-only` — **zero API cost**, zero external LLM calls)
- **Date**: 2026-12-18

---

## 1. Offline Local Graph Build & Exclusion Audit

### Build Command
```powershell
$env:GRAPHIFY_BACKEND = 'none'
graphify extract . --code-only
```

### Build Result
- **Scanned code files**: `6,285` (`619` non-code files skipped; `no LLM extraction`)
- **Graph size**: `63,622` nodes, `252,225` edges (`graphify-out/graph.json`, `graphify-out/GRAPH_REPORT.md`, `graphify-out/manifest.json`)
- **Git hygiene**: `graphify-out/` remains gitignored (`/graphify-out/` in `.gitignore`, compliant with `docs/architecture/TOOBA-GIT-HYGIENE.md`); `.graphifyignore` is versioned.

### `.graphifyignore` Exclusions Verified (`0` Leaked Entries in `graphify-out/manifest.json`)
- **Secrets & environment configs**: `App_Data/`, `**/App_Data/`, `**/dataprotection-keys/`, `secrets/`, `.secrets/`, `.credentials/`, `.env`, `.env.*`, `**/appsettings*.json`, `**/Properties/launchSettings.json`, `*.snk`, `*.pfx`, `*.p12`, `*.pem`, `*.key`, `*.cer`, `*.crt`, `*.der`, `*.jks`, `*.keystore`
- **Dependencies & lockfiles**: `.pnpm-store/`, `**/node_modules/`, `**/wwwroot/lib/`, `package-lock.json`, `**/package-lock.json`, `pnpm-lock.yaml`, `yarn.lock`, `bun.lock*`
- **Caches**: `.cache/`, `**/.cache/`, `.vs/`, `**/.vs/`, `.turbo/`, `.vite/`, `.parcel-cache/`, `.eslintcache`, `coverage/`, `.nyc_output/`, `playwright-report/`, `test-results/`, `*.tsbuildinfo`
- **Build & generated artifacts**: `**/bin/`, `**/obj/`, `**/Release/`, `**/Debug/`, `**/publish/`, `.next/`, `.next-dev/`, `dist/`, `build/`, `out/`, `artifacts/`, `.artifacts/`, `*.Designer.cs`, `*.g.cs`, `*.g.i.cs`, `*.generated.cs`, `*ModelSnapshot.cs`, `*.AssemblyInfo.cs`, `*.min.js`, `*.min.css`, `*.bundle.js`, `*.map`
- **Tool/evidence/temp directories**: `graphify-out/`, `.claude/`, `.cursor/`, `.hermes/`, `.opencode/`, `docs/evidence/`, `docs/architecture/evidence/`, `docs/opencode/tasks/`, `docs/opencode/smoke/`, `docs/ai/tasks/`, `backups/`, `logs/`, `**/TestResults/`

---

## 2. Enablement Across All 4 Tools & Additive Instruction Policy

All existing lines of `AGENTS.md` (lines 1–41), `.opencode/AGENTS.md` (lines 1–45), `C:\ECC\AGENTS.md`, `C:\ECC\CLAUDE.md`, `.cursor/rules/*.mdc` (4 existing rules), `.cursor/skills/*` (8 existing skills), and `src/backend/Host/Tooba.Host.Tests/ArchitectureBoundaryTests.cs` were preserved **100% verbatim** without rewriting or weakening any rule.

| Tool | Worktree Artifacts Installed / Updated | Enforcement Mechanism |
|---|---|---|
| **Claude** | `.claude/skills/graphify/SKILL.md` (+ `references/`), `.claude/settings.json`, `AGENTS.md` (`## graphify`) | Strict `PreToolUse` hooks (`graphify hook-guard search --strict` on `Bash\|Grep`, `graphify hook-guard read --strict` on `Read\|Glob`), `SessionStart` (`compact`), plus `AGENTS.md` |
| **Cursor** | `.cursor/rules/graphify.mdc` (`alwaysApply: true`), `AGENTS.md` (`## graphify`) | Always-on `.mdc` rule requiring Graphify orientation before `Read`/`Grep`/`Glob` + incremental `graphify update .` after source edits |
| **OpenCode** | `.opencode/skills/graphify/SKILL.md` (+ `references/`), `.opencode/plugins/graphify.js`, `.opencode/AGENTS.md` (`## graphify`), `AGENTS.md` (`## graphify`) | `tool.execute.before` plugin hook (`graphify.js`) + `AGENTS.md` instructions |
| **Hermes** | `.hermes/skills/graphify/SKILL.md` (+ `references/`), `AGENTS.md` (`## graphify`) | Project skill + `AGENTS.md` Graphify-first rule (the machine-level Hermes profile is personal and not versioned) |

---

## 3. Incremental Update Proof After Source Change

1. Added temporary symbol `verifyToobaGraphifyIncrementalSync` in `src/frontend/lib/graphify-incremental-probe.ts`.
2. Ran incremental update with `GRAPHIFY_BACKEND=none`:
   ```powershell
   $env:GRAPHIFY_BACKEND = 'none'
   graphify update .
   ```
   Output:
   ```text
   Updating code graph in . (no LLM needed)...
   AST cache: 0/1 files served from cache (0%); 1 to extract
   [graphify watch] Rebuilt: 63231 nodes, 252221 edges, 945 communities
   UPDATE_1 EXIT=0
   ```
3. Queried newly added symbol immediately:
   ```powershell
   graphify query "verifyToobaGraphifyIncrementalSync" --budget 600 --depth 2
   ```
   Output:
   ```text
   Graph: graphify-out/graph.json (63231 nodes) | Traversal: BFS depth=2 | Start: ['verifyToobaGraphifyIncrementalSync()'] | 3 nodes found
   NODE verifyToobaGraphifyIncrementalSync() [src=src/frontend/lib/graphify-incremental-probe.ts loc=L6 community=graphify-incremental-probe.ts]
   NODE GraphifySyncStamp [src=src/frontend/lib/graphify-incremental-probe.ts loc=L1 community=graphify-incremental-probe.ts]
   EDGE graphify-incremental-probe.ts --contains [EXTRACTED]--> verifyToobaGraphifyIncrementalSync() at=src/frontend/lib/graphify-incremental-probe.ts:L6
   ```
4. Removed temporary probe file and resynchronized `graphify-out/graph.json` (`EXIT=0`).

---

## 4. Documented Real Query Proof Across All 4 Tools

### 4.1 Claude Code (`claude -p`)
- **Session ID**: `b3ab13f2-df69-4a85-8105-389f4bca7b7c` (`EXIT=0`, `42.08 s`, `PreToolUse` hook confirmed active)
- **Graphify Commands Executed by Claude**:
  ```powershell
  $env:GRAPHIFY_BACKEND = 'none'
  graphify query "how is PromotionModule registered into ToobaModuleComposition" --budget 1200 --depth 2
  graphify path "ToobaModuleComposition" "PromotionModule"
  graphify explain "PromotionModule"
  ```
- **Matched Nodes / Edges**:
  - 4-hop `EXTRACTED` path: `ToobaModuleComposition <-contains- ToobaModuleComposition.cs -imports-> Tooba.Promotion.Infrastructure.DependencyInjection <-contains- PromotionModule.cs -contains-> PromotionModule`
  - `ToobaModuleComposition` (`src/backend/Host/Tooba.Host/Composition/ToobaModuleComposition.cs` `L53`), `Modules` (`L58`), `AddToobaModules()` (`L106`)
  - `PromotionModule` (`src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure/DependencyInjection/PromotionModule.cs` `L28`), `PromotionModule.AddServices()` (`L34`)
- **Source-Verified Answer**: `ToobaModuleComposition.cs:70` registers `new PromotionModule()` inside `Modules` (`L58`) and dispatches `module.AddServices(...)` at `L113`; `PromotionModule.AddServices` is defined at `PromotionModule.cs:34`.

### 4.2 Cursor (`.cursor/rules/graphify.mdc` + Cursor Explore Runner)
- **Agent Run ID**: `8d8c7c3c-6c7f-4a54-90f9-02dcad6e8505` (`alwaysApply: true` verified before exploration)
- **Graphify Commands Executed by Cursor**:
  ```powershell
  $env:GRAPHIFY_BACKEND = 'none'
  graphify query "ToobaModuleComposition AddPromotionModule" --budget 1000 --depth 2
  graphify path "ToobaModuleComposition" "AddPromotionModule"
  graphify explain "ToobaModuleComposition.AddToobaModules()"
  graphify query "PromotionModule OrderModule" --budget 1000 --depth 1
  ```
- **Matched Nodes / Edges**:
  - `ToobaModuleComposition.AddToobaModules() --> IToobaModule.AddServices() [calls] [INFERRED 0.85] ToobaModuleComposition.cs:L113`
  - `OrderModule --implements [EXTRACTED]--> IToobaModule at=.../OrderModule.cs:L49`
  - `PromotionModule --implements [EXTRACTED]--> IToobaModule at=.../PromotionModule.cs:L28`
- **Source-Verified Answer**: Host uses explicit module list composition (`new OrderModule()` at `ToobaModuleComposition.cs:68`, `new PromotionModule()` at `L70`, `module.AddServices(...)` loop at `L111–116`).

### 4.3 OpenCode (`opencode run`)
- **Session ID**: `ses_d7885ef2fffeNgYcTXGEsodn8H` (`EXIT=0`, `27.77 s`, `.opencode/plugins/graphify.js` `tool.execute.before` banner confirmed in raw JSON event stream)
- **Graphify Command Executed by OpenCode**:
  ```powershell
  $env:GRAPHIFY_BACKEND = 'none'
  graphify query "ArchitectureBoundaryTests architecture boundary tests" --budget 1200 --depth 2
  ```
- **Matched Nodes**:
  - `ArchitectureBoundaryTests` (`src/backend/Host/Tooba.Host.Tests/ArchitectureBoundaryTests.cs` `L45`, `364` connected nodes found, `19` returned within `1200`-token budget)
  - `Host_composes_modules_from_explicit_list` (`L47`), `No_global_business_dbcontext_exists` (`L76`), `Domain_does_not_reference_infrastructure_or_host` (`L96`), `Application_does_not_reference_host` (`L117`), `Module_infrastructure_does_not_reference_foreign_module_infrastructure_or_persistence` (`L133`), `Non_host_projects_do_not_reference_foreign_module_infrastructure` (`L157`), `Module_contracts_are_not_a_dumping_ground_or_persistence_leak` (`L181`), `Building_blocks_do_not_depend_on_host_or_modules` (`L193`)
- **Source-Verified Answer**: Confirmed `ArchitectureBoundaryTests` at `L45`, `No_global_business_dbcontext_exists` at `L76–94`, and `Application_does_not_reference_host` at `L117–131`.

### 4.4 Hermes (`hermes chat -Q`)
- **Session ID**: `local-b48f0da386cebc72627e450dfca4bb123e0040735c38edce84f70d0d892d7469` (`EXIT=0`, `54.22 s`)
- **Graphify Commands Executed by Hermes**:
  ```bash
  GRAPHIFY_BACKEND=none graphify query "Where is OrderModule defined and what interface does it implement?" --budget 1200 --depth 2
  GRAPHIFY_BACKEND=none graphify explain "OrderModule"
  ```
- **Matched Nodes / Edges**:
  - `NODE OrderModule` (`src/backend/Modules/Order/Tooba.Order.Infrastructure/OrderModule.cs` `L49`)
  - `NODE OrderModule.AddServices()` (`OrderModule.cs` `L55`)
  - `NODE IToobaModule` (`src/backend/BuildingBlocks/Tooba.ModuleContracts/Module.cs` `L12`)
  - `OrderModule --> IToobaModule [implements] [EXTRACTED] OrderModule.cs:L49`
- **Source-Verified Answer**: `OrderModule` (`public sealed class OrderModule : IToobaModule`) is defined at `OrderModule.cs:49` with `AddServices(...)` at `L55`, implementing `IToobaModule` at `src/backend/BuildingBlocks/Tooba.ModuleContracts/Module.cs:12`.

---

## 5. Enforcement Level per Tool

| Tool | Enforcement | Verified behavior |
|---|---|---|
| **Claude** | **Hard block** (`--strict`) | With no `graphify query`/`explain`/`path` in the last `GRAPHIFY_HOOK_STRICT_TTL` seconds (default `1800`), the first raw `Read` of an indexed file in a session returns `permissionDecision: "deny"` with the instruction to run `graphify query` first. After one query, reads are allowed. The block fires at most once per session; `Bash` and `Glob` stay advisory. |
| **OpenCode** | Automatic injection + instructions | `.opencode/plugins/graphify.js` prepends the Graphify reminder to the first shell command of each session (observed in session `ses_d7885ef2fffeNgYcTXGEsodn8H`), and `AGENTS.md` makes orientation mandatory. |
| **Cursor** | Always-applied rule | `.cursor/rules/graphify.mdc` (`alwaysApply: true`) is loaded into every agent context. Cursor has no project-level pre-tool deny hook in this setup. |
| **Hermes** | Instructions + skill | `AGENTS.md` and `.hermes/skills/graphify/SKILL.md`; Hermes ran `graphify query` and `graphify explain` before reading source. |

Strict-mode proof (`ToobaModuleComposition.cs`, fresh session ids):

```text
A) GRAPHIFY_HOOK_STRICT_TTL=0, first Read  -> {"permissionDecision":"deny","permissionDecisionReason":"graphify strict mode: ... Run `graphify query \"<your question>\"` ... FIRST ..."}
B) same session, second Read               -> additionalContext only (one block per session)
C) after `graphify query "ToobaModuleComposition PromotionModule"`, new session Read -> additionalContext only (allowed)
```

Kill switch for emergencies: `GRAPHIFY_HOOK_STRICT=0`.

---

## 6. Architecture Guard Cannot Be Bypassed by Graphify

- Graphify never edits source, tests, project files, or build configuration. `.graphifyignore` only scopes graph extraction; it has no effect on `dotnet build`, `dotnet test`, or frontend tooling.
- No Git hooks were installed (`core.hooksPath` unset; the shared `.git/hooks` directory contains only samples), so Graphify cannot skip or rewrite commit-time checks.
- `.claude/settings.json` contains only Graphify `PreToolUse`/`SessionStart` hooks: no `permissions.allow` entries, no `bypassPermissions`, and no test or build commands. The OpenCode plugin only prepends an `echo` reminder to the first shell command.
- Every instruction block states that Graphify is orientation only and never overrides `AGENTS.md`, ECC, OpenSpec, `docs/opencode/iso-rules/*`, `ArchitectureBoundaryTests`, or `ARCHITECT-QUALITY-GATE.md`. Pre-existing instruction lines are unchanged (`git diff` shows additions only).
- `src/backend/Host/Tooba.Host.Tests/ArchitectureBoundaryTests.cs` is byte-identical to its pre-change SHA256 (`C47A129089338C219866F72E0356644D77D6E3666AF186B1702F67880683A229`).
- Guard run after integration:

  ```text
  dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj --filter "FullyQualifiedName~ArchitectureBoundaryTests"
  Passed!  - Failed: 0, Passed: 8, Skipped: 0, Total: 8 - Tooba.Host.Tests.dll (net8.0)
  ```
