# TOOBA-S11-A-OWNER-LIMITS-FORM-FINAL — Worker acceptance record

Task: `TOOBA-S11-A-OWNER-LIMITS-FORM-FINAL`
Authority: issued contract `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-LIMITS-FORM-FINAL.md` (Protocol TOOBA-OPENCODE-DELIVERY-V1@1.5.3)
Branch / worktree: `opencode/iso-agents-002`, existing `SarvNewVer-opencode-iso-002` worktree (`:3000` frontend, `:5088` Host untouched)
Expected minimum architect base: `05a2e5fecd18200619fe32a234d91b5279667120` (verified ancestor of HEAD)
Task commit at start: `8d4fd28ab0df6d0d05012f9dbe9b09da804bab41`
Official final Fast Build id: `MLiPiqnODOEEGVKAujcDX` (mtime `2026-12-20 11:30:23 +0330`; exactly one build this task)
Worker verdict: **READY_FOR_ARCHITECT_REVIEW** (all applicable gates PASS; RU browser runtime limitation documented below)
Terminal worker state: **STOP_FOR_ARCHITECT**

Machine-readable companions: `acceptance-matrix.json` (L01–L14), `browser-evidence.json` (52 checks, console, request trace), `gates-receipts.json` (commands/exits/counts, identity, AQ-01..AQ-08, changed files/LOC), `screenshot-manifest.json` (15 PNG hashes; PNGs kept local, not committed).

> This is **design-preview** work only. It does not mutate live campaigns, send real letters/participation requests or notifications, and does not claim production usage enforcement, real settlement or seller dispatch. Real backend cap reservations, order redemption, funding/valuation/partner master, materially complete seller letters and schema-1 economic execution remain separate known contracts. This record is worker evidence, not an architect gate certificate or owner UAT.

## Runtime identity (actual, discovered live)

| Item | Value |
| --- | --- |
| Next `:3000` | pid `31600`, `next start`, started `2026-12-20 11:31:39` local — serving the build above (started after BUILD_ID mtime) |
| Build id | `MLiPiqnODOEEGVKAujcDX`; `✓ Compiled successfully`, `✓ Generating static pages (132/132)`; prebuild `test:promotion-i18n` 14/14 |
| Host `:5088` | pid `37540` (wrapper `39296`), `.tmp-dev-dual-edition/host/Tooba.Host.exe`, contentRoot `src/backend/Host/Tooba.Host`, **started `2026-12-20 07:41:55` before task edits and never restarted/rebuilt**; `GET /health` → `200 {"status":"ok"}` |
| Edition / run | `Marketplace`, runId `8c4c701ed93f4fb88a6b70599f5a6edb` (`.tmp-dev-dual-edition/active.json` + launch json); hostSha `00F7558D110C28E4E60A03156EF1EF4737DB572B770FA7DF8D013B190168E1D9` |
| Database | `tooba_marketplace` (Marketplace run connection reference `marketplace`; live Host stdout log references `tooba_marketplace`) |
| Active languages | `GET /v1/languages` → `fa-IR` (fa, rtl, default) and `en-US` (en, ltr) only |
| Routes | `/fa/admin/promotions/design-preview` 200; `/en/admin/promotions/design-preview` 200; `/ru/...` server 200 via middleware rewrite, browser redirects to `/fa` (RU not reachable in this runtime — see limitations) |
| Source identity | 24 in-scope files, 403,754 bytes, sha256 `1f5f0a4101ccbca27a68c8f72881be29776cadb5668b54650dcaa588bd5d738b`; max LOC 758 (`design-preview-screen.tsx`); zero files ≥800 LOC |

## Scope actually changed (24 source files, preview + central copy only)

Modified (12): `design-preview-screen.tsx`, `preview-limits.tsx`, `preview-model-campaign.ts`, `preview-model-final-preview.ts`, `preview-model-final-preview.test.ts`, `preview-model-participation.ts`, `preview-model-reward-definition.ts`, `preview-model-rewards.ts`, `preview-model-rules.ts`, `preview-model-simulation.ts`, `preview-tier-v2.ts`, `src/frontend/package.json` (adds the new central i18n test to `test:promotion-i18n` / `test:i18n`).

Added (12): `preview-limits-model.ts` (497), `preview-limits-witnesses.test.ts` (494), `preview-limits-benefits.tsx` (240), `preview-limits-inputs.tsx` (202), `preview-limits-funders.tsx` (159), `preview-limits-funder-model.ts` (92), `preview-simulation-settle.ts` (116), `preview-simulation-types.ts` (97), `preview-simulation-funder.ts` (66), `preview-simulation-party.ts` (61), `src/frontend/lib/i18n/promotion-limits-form-messages.ts` (258), `promotion-limits-form-messages.test.ts` (36).

Tracked diff: 12 files, +850 / −501. New files: 2,330 lines. No `src/backend` change (the pre-existing dirty `PartyDevelopmentSeedGateway.cs` is untouched and excluded). No `src/frontend/design-system` change (MoneyInput / MessageBox / AppGridSelectionDialog / AppDataGrid / pager / DatePicker unchanged). No app shell or global CSS change. No guard, baseline, test-discovery or existing-test modification. No new reward family.

## Requirement closure

- **R01 layout/localization.** Exactly four approved sections in order (بودجه کمپین / محدودیت‌های عمومی / محدودیت مزایا / سقف تعهد تأمین‌کنندگان; EN Campaign budget / General limits / Benefit limits / Funder commitment caps), balanced at 1440/1280, stacked at 390 with no horizontal overflow; labels above inputs, aligned controls, segmented/radio binary choice with ARIA names; developer narrative, as-of, raw IRR code, `seller-1`, UUIDs and mock KPIs removed; single global preview notice retained. Central `promotion-limits-form-messages.ts` fa/en/ru maps (identical keys, ordered sections) selected by registry culture; FA digits/grouping + ریال suffix.
- **R02 campaign budget.** One source: limited/unlimited (explicit unlimited distinct from blank and zero), MoneyInput in campaign currency only when limited, blank start (no fake seeded amounts), unrestricted retain-last-valid on toggle without participating when inactive, malformed raw text retained and blocking save/review/simulate until corrected, explicit zero = zero capacity. Budget is total campaign-funded cost; remaining = cap − consumed/reserved; unknown valuation stays fail-closed.
- **R03 general limits.** Exactly four limits: max distinct grant-acquiring orders, per-customer campaign-using orders in the selected window (whole campaign/daily/weekly/monthly, default whole campaign), per-order sum of monetary benefits (gift units and points stay separate); nonnegative safe integers / exact minor units; invalid never coerced; failed/no-grant order consumes nothing; boundary exact-equal passes, next exceeds. Existing `claimPolicy`/`couponCode` preserved as compact "نحوه استفاده" sub-row inside the general section (auto/code toggle, conditional uppercase coupon input).
- **R04 benefit + tier caps.** One consolidated table covering all supported families (cart/line %, fixed, nth-item, price per unit, fixed combo/bundle, quantity/spend tiers, unified gift items/packs, choice gift, free/%/fixed shipping, v2 deferred credit, v2 loyalty points, readable legacy) with unit-appropriate cap per row and explicit unlimited/limited state; loyalty integer points `min(computed, cap)` with no money input; indivisible gift/bundle complete applications or none; special price never mutated to fit money cap. Tiers: quantity and spend, every authored tier and every same-kind benefit enumerated, stable tier/tier-benefit identity (not index/text/kind), optional single aggregate monetary cap only for multi-monetary tiers; final = only final tier (lower caps never reduce higher grant), cumulative = per-tier individual caps then tier aggregate then overall caps; legacy scalar tier expansion stable; clone/reorder/delete remap/prune IDs and orphan caps/raw errors.
- **R05 funder commitments.** Derived from effective default campaign funding + effective per-benefit overrides via the canonical resolver: one platform row when used, one row per unique stable partner identity (never duplicated across benefits), seller default row ("پیشفرض هر فروشنده") applied **independently per seller** with specific override replacing the default for that identity, min with authoritative cap if available; no seller share → no row. Exceptions reuse the existing `AppGridSelectionDialog`/`AppDataGrid` consumer: read-only membership (no checkboxes/select/add/remove/confirm), fixed search, 8-row real server paging, true total, localized names, row-level set-cap/reset exception action, honest loading/error states, no client-supplied identity. Caps are max funded share; stale/orphan caps never apply; material cap/funding changes enter the fingerprint.
- **R06 single resolver + simulation.** One pure versioned v2 resolver consumed by form, validation, draft roundtrip, simulator and material fingerprint; v2 wins over legacy for represented fields, legacy preserved via compatibility projections; no duplicate budget/cap counter (simulation no longer initializes remaining from `campaign.limits`); greedy reduction to greatest authorized amount fitting all caps for divisible monetary outcomes, complete-application-or-none for protected/atomic outcomes, exact allocation reconciliation via the existing canonical split, zero capacity = no positive grant. All §7 witnesses proven by `preview-limits-witnesses.test.ts` (16/16).

## Gates (run on the integrated candidate)

| Gate | Result |
| --- | --- |
| `npm run typecheck` (`tsc --noEmit`) | exit 0, clean |
| Design-preview focused suite (`node --experimental-strip-types --test app/admin/promotions/design-preview/*.test.ts`, 28 files) | **248/248 pass**, 0 fail |
| `preview-limits-witnesses.test.ts` (incl. §7 vectors) | **16/16 pass** |
| `npm run test:promotion-i18n` | **14/14 pass** |
| `npm run test:i18n` | **34/34 pass** |
| `npm run test:architecture` (6 guard files, 11 tests) | 8 pass, **3 pre-existing reds, no increase**: FE-FOLDER-001=23, FE-FOLDER-002=9, FE-SIZE=15 (identical to baseline; zero in-scope paths in any violation list; FE-BOUNDARY & FE-BOUNDARY-001 pass; no guard/baseline edit) |
| Host `ArchitectureBoundaryTests` (`dotnet test ... --filter FullyQualifiedName~Tooba.Host.Tests.ArchitectureBoundaryTests --no-build`) | **8/8 pass**, 0 failed, 0 skipped (current artifacts; zero backend edits) |
| Official existing Fast Build (`npm run build`) | **1 run**, exit 0, BUILD_ID `MLiPiqnODOEEGVKAujcDX` |
| Single consolidated real-Chromium walkthrough on serving build | **51/52 PASS**; sole fail = intentional `L01-RU` runtime reachability probe (documented below); **0 console errors**; 15 screenshots |

## Acceptance matrix L01–L14

| ID | Status | Proof (see `acceptance-matrix.json` for full detail) |
| --- | --- | --- |
| L01 | PASS (RU browser: NOT_REACHABLE_IN_RUNTIME) | Real Chromium fa+en at 1440×900 / 1280×800 / 390×844: present, within viewport, ordered, overflowX −17; screenshots `l01-fa-*`/`l01-en-*`; RU catalog parity test; `/ru` → `/fa` redirect screenshot |
| L02 | PASS | UI: limited 2,000,000 ↔ unlimited preserves value, zero roundtrip, invalid text retained/blocked/restored; model: budget ladder 400k→300k→250k→200k, zero→no grant, unlimited≠zero, legacy seed invents no caps |
| L03 | PASS | UI: max-orders invalid kept then restored, four customer periods, claim code uppercase reveal/auto-hide; model: N−1 vs N counter, no-grant no consume, distinct period facts, ISO instant boundary, per-order monetary cap 120k+120k→200k |
| L04 | PASS | UI: 4 benefit rows with independent cap inputs edited 300000 / 100000 / 50 pts / 300000, invalid cap error & clear; model: all families in 248/248 suite + points 20→15, 0→none, seller 100k remainder maximization |
| L05 | PASS (RU browser: NOT_REACHABLE_IN_RUNTIME) | Model: final 250k vs cumulative 350k (overall 300k), raw contribution vector [180k,450k], stable-key cap pruning, tier sum cap; UI fa+en: tier rows/caps 100,000 & aggregate 250,000; screenshots `l05-fa-tiers`, `l05-en-tiers`, `l04-l05-limits-caps` |
| L06 | PASS | UI: shared plan platform 20 / seller 30 / partners 25+25 = 100%, per-benefit override 10/40/25/25 = 100%, derived rows platform + seller default + 2 unique partners (eligible 502), saved caps 500,000/100,000/60,000/40,000; model: independent per-seller defaults, A 60k does not restrict B, partner cap summed across benefits |
| L07 | PASS | Live roster 502 sellers; exceptions dialog: 8 rows/page real server paging, page 2 differs, search filters, read-only (0 membership controls), one exception 60,000 roundtrip persists, funder rows unchanged; network: only read-only query POSTs, no membership mutation |
| L08 | PASS | 16/16 witness vectors (gift pack 80k vs 50k/80k remaining, provider split 30/20/20/15/15 → 300k/200k/200k/150k/150k, seller-own 100k cap rounding, points, tiers, periods) + 248/248 family tests; live draft simulator honestly shows `sim-money-unavailable` (draft never active) and reacts to edits (L09) |
| L09 | PASS | Stale legacy lifecycle false→true→false on reselect/browse; live funding rows for 4 funders not blocked; funding edit breaks simulation and restore recovers; fingerprint excludes accepted seller on budget change and restores on revert |
| L10 | PASS | UI: save/reopen persists; Back cancels unsaved; invalid malformed cap persists across tabs, blocks review with notice, clears after fix; duplicate opens independent copy and saves distinct `campaign-copy-*` row; delete removes copy only; legacy box + explicit convert → four v2 sections, Back cancels without converting. Request trace below |
| L11 | PASS (RU browser: NOT_REACHABLE_IN_RUNTIME) | `test:promotion-i18n` 14/14 + `test:i18n` 34/34 (fa/en/ru key parity, culture resolution, placeholders); UI labels/aria + labelled radiogroups; EN page no Persian leakage; locale fa/en text checks on limits+tiers; **0 console errors** |
| L12 | PASS | Design-preview suite 248/248 unchanged existing tests (incl. 40/8 quantity, 50/8 fixed combination, 20/8 gift, decimal currency, credit, loyalty, multi-partner funding, item scope, participation review); browser smoke: all eight accepted tabs open on the edit workspace |
| L13 | PASS | FE guards: 23/9/15 baseline unchanged, 0 in-scope violations, FE-BOUNDARY pass, no guard edits; Host ArchitectureBoundaryTests 8/8; AQ-01..AQ-08 findings with references in `gates-receipts.json` |
| L14 | PASS | Runtime identity table above (live Next build id, Host pid/edition/runId, `tooba_marketplace`, health 200, `/v1/languages`, localized routes); only explicit in-scope files staged; fast-forward push; remote confirmed after push |

### Exact no-write request trace (full walkthrough)

81 HTTP requests observed by the browser: **71 GET** + **10 POST**; the only non-GET requests are read-only CQRS query posts to `POST /v1/admin/promotion-item-scopes/resolve` and `POST /v1/admin/promotion-item-scopes/seller-roster`. `PUT/PATCH/DELETE`: **0**. Canonical promotion/participation/notification writes: **0**. Unexpected non-GET: **0**.

### Legacy compatibility (R06)

Legacy drafts keep prior semantics, periods, counters and snapshots untouched; `previewIsLimitsV2` gates the v1 path; the legacy box offers an explicit conversion (seeding v2 via `previewSeedLimitsV2FromLegacy` with no invented caps); Back cancels without converting (verified in L10).

## AQ-01..AQ-08 findings (worker, requires architect audit)

- **AQ01 central multilingual architecture** — PASS(candidate): new central catalog `lib/i18n/promotion-limits-form-messages.ts` with fa/en/ru identical-key maps resolved by registry culture; parity test; no feature-local dictionary.
- **AQ02 clean backend layering** — PASS(candidate): zero `src/backend` edits; Host architecture 8/8.
- **AQ03 clean frontend layering** — PASS(candidate): changes confined to `design-preview/*` + `lib/i18n/promotion-limits-form-messages*`; FE-BOUNDARY / FE-BOUNDARY-001 pass; design-system imports via public index.
- **AQ04 CQRS** — PASS(candidate): no new command/endpoint; read-only roster/resolve queries reused; preview state memory-only; 0 mutating/canonical writes.
- **AQ05 component reuse** — PASS(candidate): zero `design-system` edits; AppGridSelectionDialog, AppDataGrid pager/search, MoneyInput, Field/Input reused through public exports.
- **AQ06 physical folder ownership** — PASS(candidate): 22 files in `design-preview/`, 2 in `lib/i18n/`; FE-FOLDER-001/002 unchanged; violations contain no in-scope paths.
- **AQ07 responsibility/size** — PASS(candidate): all 24 files < 800 LOC (max 758); FE-SIZE=15 identical; no baseline/guard edit.
- **AQ08 module/Host separation** — PASS: Host `ArchitectureBoundaryTests` 8/8 (the eight named tests listed in `gates-receipts.json`).

## Graphify (offline, `GRAPHIFY_BACKEND=none`, no cloud extraction, no graph output committed)

- Root graph queries (depth 2, each truncated to ~2000-token budget): limits form/resolver/simulator, benefit/tier caps, funder commitments, source-size guard, MoneyInput invalid behavior (graphify-out/graph.json 63,752 nodes).
- Incremental update after source changes: `GRAPHIFY_BACKEND=none graphify update src/frontend/app/admin/promotions/design-preview --no-cluster` → 128 files, Rebuilt (no clustering) 1,752 nodes / 6,776 edges, exit 0; `... src/frontend/lib/i18n --no-cluster` → 49 files, 238 nodes / 472 edges, exit 0. Local subdirectory graph output removed after the run; `graphify-out/` remains gitignored.

## Honest limitations

1. **RU browser rendering is NOT_REACHABLE_IN_RUNTIME**: the active Language Registry exposes only `fa-IR` and `en-US`; `/ru/admin/promotions/design-preview` is rewritten/redirected to `/fa` (observed pathname `/fa/admin/promotions/design-preview`, lang `fa-IR`, dir `rtl`, no Cyrillic). RU catalog parity (keys, placeholders, section order) is proven by tests. No registry/DB mutation was performed to force RU. L01/L05/L11 are otherwise PASS on FA/EN browser + model + catalog tests.
2. **L08 live simulator honesty**: editable preview drafts are never active, so the live card shows `sim-money-unavailable` rather than a vacuous settlement; exact monetary vectors are proven by the 16/16 witness tests and the simulator reads the v2 resolver.
3. **No production claims**: design-preview only; no real usage enforcement, settlement or seller dispatch; real backend cap reservations, redemption, partner/valuation master, seller letter delivery and schema-1 economic execution remain separate contracts.
4. **FE debt**: the three pre-existing branch reds (23/9/15) remain identical to baseline; not introduced or altered by this task.
5. **Run/rework record**: 1 official Fast Build. The local Chromium walkthrough driver was invoked 6 times against the same serving build (1 aborted at driver startup on a script syntax error; completed runs produced 9 → 12 → 15 → 15 screenshots with console-error groups 4 → 1 → 0 → 0) while driver selectors/assertions were corrected (duplicate naming-key semantics, read-only query POST allowlist, grid/dialog row selectors). No UI source was modified after the build and no rebuild occurred; the final completed run is the 51/52 PASS recorded in `browser-evidence.json`. Task wall time derived from file mtimes ≈ 10:20–13:05 local on 2026-12-20. Actual token cost not measured.

## Constraints honored

- No new branch/worktree/port/DB/migration/Docker/reseed; existing Marketplace DEV `:5088`/`:3000`/`tooba_marketplace` preserved; no SingleStore edition switch; Host not restarted or rebuilt.
- No backend/schema/Host edits; excluded pre-existing dirty `PartyDevelopmentSeedGateway.cs` and all foreign dirty/untracked artifacts.
- No shared component (MoneyInput, MessageBox, AppGridSelectionDialog, DatePicker, AppGrid, pager), app-shell or global-CSS modification; only narrow in-campaign model/evaluator/fingerprint/validation/UI wiring.
- No silent change to gift, credit, loyalty, quantity precision, item scope, customer selector, claim/coupon, funding or seller participation rules; accepted tests unchanged and green.
- No guard/test/baseline/discovery edits; no new guards; no skipped tests.
- Design-preview is memory-only; no canonical business writes, real letters or notifications.
- No Paperclip activation, adapter/model/budget change or waking other agents.
- Raw PNGs/logs kept local (gitignored); curated evidence only.

## Owner UAT path (`:3000`, design-preview only)

`/fa/admin/promotions/design-preview` (or `/en/...`) → open/create a draft → tab "محدودیت‌ها" / "Limits":
1. Campaign budget: choose نامحدود / محدود, enter amount (zero allowed; blank limited shows validation); check unlimited hides the amount and switching back preserves it.
2. General limits: max orders, per-customer usage + period, per-order monetary benefit sum, claim/coupon "نحوه استفاده" row.
3. Benefit limits (with a benefits + tiered benefit): one row per benefit with independent cap; tier rows show per-tier-benefit caps and aggregate tier cap when monetary.
4. Funder commitment caps: derived platform/seller-default/partner rows (after authoring a shared funding plan), per-row caps, "مشاهده و تنظیم استثناها" opens the read-only 502-seller dialog with 8-row server paging/search and per-row set-cap.
5. Simulator tab reacts to edits (stale legacy not used); saving keeps preview-memory drafts; duplicate/delete/legacy convert behave as in L10.
