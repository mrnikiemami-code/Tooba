# TB-297 final closure & workspace cleanup evidence (HEAD 82c9767c)

## Workspace audit / cleanup
- Canonical: `D:\Users\User\source\repos\SarvNewVer-opencode-iso-002` (git, branch `opencode/iso-agents-002`).
- Similarly named `D:\Users\User\source\repos\SarvNew-Veropencode-iso-002`: **not a git repository**, contained only empty directories
  (`docs/opencode/tasks/TB-296-P1-C-INTEGRATION`), **0 files**, no unique commits/config/untracked payload. Audited manifest recorded; directory safely removed.
- Runtime referenced paths only canonical: Host PID path `.tmp-dev-dual-edition/host/Tooba.Host.exe` with content root canonical; Next started from canonical `src/frontend`; `scripts/dev/*.cmd` resolve `%~dp0`; no `SarvNew-Veropencode` references in `.opencode`, `.cursor`, scripts, AGENTS or TB-297 evidence.
- `.tmp-catalog-guard` worktree and local `catalog-guard-verification` removed. Temporary Catalog branches retired with provenance:
  `architect/catalog-variant-schema-guard` `ec6f294c09e36123965c6dfea8d2a94e268b9462` (source `9db9f4841…`; evidence integrated at HEAD) and
  `architect/tb297-catalog-integration` `7e6400fb1f58f822047d6e03512288814bcc4f65` (ancestor of HEAD `82c9767c`).
  Remote refs deleted; commit SHAs/content preserved here and in the integrated branch. No new branches/worktrees; main untouched.

## Integrated Catalog validation (canonical HEAD 82c9767c)
- Backend built once: `dotnet publish` Host (single-node, NuGet audit off) → `Tooba.Host.dll` SHA256 `6BCED6EFEC27047ACA8B9E81825C75C567DD9549A152862D45835AB1FFF09363`.
- Existing DEV MP, integrated Host temporarily installed under the managed stop-lease with manifest SHA updated coherently; no second listener.
- Missing live focused cases on TB297 product `01a229ea-308d-7000-90a7-53c7481a8167`:
  - selected/unbound axis (unknown definition/option) → **400 `workspace.variant.create.rejected`**; PG variants stayed **1**.
  - wrong option for color definition → **400 `workspace.variant.create.rejected`**; PG variants stayed **1**.
  - inactive-axis runtime proof: **NOT_RUN** — DEV catalog has no inactive definition/option; creating an inactive global fixture or running Testcontainers is prohibited by the owner policy. Source guard trace covers inactive effective binding; no PASS claimed.
- Earlier candidate runtime evidence retained: `ec6f294c` — unbound 400/PG unchanged, duplicate 400/PG unchanged, valid Draft + API/PG readback, canonical 204 cleanup; candidate DLL `45C39411…`.
- Restored original prepared Host `38E5CF13C3C19E75792248D95D5EE9599BB3351079562DC5BC664C85A859EC18` and manifest; SingleStore PID 34464 health 200; temp integrated host/backup removed.

## Receipt / AQ
- 12/12 PASS preserved (S01–S12; `S01-S12-EVIDENCE-INDEX.md`, FINAL-LEDGER.json). Receipt **BLOCKED**: original machine-readable `ACCEPTANCE-MATRIX.json` is absent; no synthesized matrix or self-acceptance. Gate self-test PASS (positive + 14 negatives).
- AQ evidence completed by source trace: AQ01 localization registry/`ILanguageLookup`/FA-EN browser logs; AQ02 Host target guard, module composition, DataProtection, transport/outbox, permission/bootstrap boundaries; AQ03/AQ05 **N/A** (no frontend production diff); AQ04 MediatR/Result/owner command trace; AQ06/07/08 changed-path/dependency/size audit (integrated source: only `ProductVariantDirectory.cs` + `ProductVariantMatrixTests.cs`; no new dependency/endpoint/locale/migration; prior Host 38/38 + runner 7/7 guard results; frontend architecture 26/23/9 pre-existing unrelated). OpenSpec remains N/A under governance, not a PASS execution.
- No database reset, migration, frontend rebuild, broad regression, new DB/Host, or source merge. Both DBs preserved; seed/commissioning rows retained.
