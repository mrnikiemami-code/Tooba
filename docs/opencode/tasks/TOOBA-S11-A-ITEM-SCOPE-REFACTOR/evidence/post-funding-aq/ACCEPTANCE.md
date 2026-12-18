# TOOBA-AQ-POST-FUNDING — Worker Execution Evidence

Task: `TOOBA-AQ-POST-FUNDING-CLAUDE-FINAL` (architect-local execution arm)
Status: **READY_FOR_ARCHITECT_POST_FUNDING_REVIEW**
Machine-readable: `aq-results.json`

> This is worker evidence for architect independent review. It is **not** an architect AQ certificate and **not** owner UAT. AQ-01..AQ-08 are recorded as `LOCALLY_EXECUTED_PASS_REQUIRES_ARCHITECT_AUDIT` except AQ-08 (Host suite) which is `LOCALLY_EXECUTED_PASS`.

## Identity

| Field | Value |
| --- | --- |
| Branch | `opencode/iso-agents-002` |
| Baseline SHA | `eed870bca0a9cd56cae26038416ec55cd9f42d66` |
| Handoff commit | `7168f269fda7fe46cd56e03daf5133d176aa5f1d` (local HEAD = remote HEAD before worker commit) |
| CANDIDATE.patch blob | `cced97a44efa57bba7f73d8943f6f248bb7d8825` |
| CANDIDATE.patch SHA256 | required `f8021368…5a31f11` = observed `f8021368…5a31f11` |
| Patch extraction | `git cat-file blob` (avoids Windows CRLF conversion) |
| Official Fast Build | exactly **1** — Build ID `efet3Ta94KTCrxWPgGTH8`, mtime `2026-12-18 14:43:03 +0330` |
| Source identity | sha256 over 51 changed+added src files = `88515e4d27ef9dd4e33e4a9fae243936e241ccadafb42f57d106a9674769a470` |
| Runtime | Next pid 25340 `:3000` (build above); Host pid 24172 `:5088` managed, healthy, `SingleStore / dev-singlestore / store-alpha / tenant-alpha` |
| HTTP design-preview | fa 200 / 19205 B, en 200 / 19173 B, ru 200 / 19205 B |

## Gates

| Gate | Command | Result | Log |
| --- | --- | --- | --- |
| Typecheck | `npm run typecheck` (`src/frontend`) | exit 0, clean | `logs/01-typecheck.log` |
| Design-preview native suite (incl. new architecture message tests) | `node --experimental-strip-types --test app/admin/promotions/design-preview/*.test.ts lib/i18n/promotion-{economic,reference}-messages.test.ts lib/i18n/customer-audience-messages.test.ts lib/i18n/promotion-preview-architecture-messages.test.ts` | 227/227 pass | `logs/02-design-preview-suite.log` |
| Promotion i18n | `npm run test:promotion-i18n` | 10/10 pass | `logs/03-promotion-i18n.log` |
| Customer-targeting mount suite | `npm run test:customer-targeting` | 15/15 pass | `logs/04-customer-targeting-mount.log` |
| Frontend architecture | `npm run test:architecture` | 8 pass / 3 pre-existing red | `logs/05-frontend-architecture.log` |
| Host `ArchitectureBoundaryTests` | `dotnet test … --filter "FullyQualifiedName~ArchitectureBoundaryTests"` | **8/8 passed, 0 failed, 830 ms** | `logs/06-host-architecture-boundary.log` |
| Official Fast Build | `npm run build` (`src/frontend`) | `BUILD_EXIT=0` | `logs/00-official-fast-build.log` |

### Architecture red is pre-existing, not a candidate regression

`npm run test:architecture` fails on three true guards. Their `actual:` values at current HEAD vs. the same guard rules evaluated against baseline `eed870bca` blobs (`git show`, script `/tmp/aq-guard-at-baseline.mjs`):

| Guard | Baseline `eed870bca` | Current HEAD | Delta |
| --- | --- | --- | --- |
| FE-FOLDER-001 | 23 | 23 | 0 |
| FE-FOLDER-002 | 9 | 9 | 0 |
| FE-SIZE | 18 | 15 | −3 fixed |

Fixed FE-SIZE paths: `preview-funding.tsx`, `preview-model-rewards.ts`, `promotion-preview-messages.ts`. Introduced: 0. Remaining violation paths are non-task files. No guard, threshold, baseline JSON or package script was edited (`guardEditsMade: false`). Precedent for the same branch red: `evidence/unified-gifts/ACCEPTANCE.md`.

## Browser verification (real Chromium, Playwright)

### Participation & Funding matrix — 51/51 PASS, 0 console errors

`browser-evidence.json`, `browser-run.log`, `logs/07-funding-matrix.log`, `screenshots/`.
FA/EN/RU desktop 1440 plus FA 390/768: canonical effective split renders (not platform-only), live simulator strip reflects authored split, seller-owned implicit acceptance with no invitation UI and no deadline field, live draft not blocked when settled, no horizontal overflow.

### Eight-tab sweep — 48/48 cells PASS, 54 checks, 6/6 direction assertions, 0 console errors

`tab-sweep/tab-sweep-evidence.json`, `tab-sweep/tab-sweep-run.log`, `tab-sweep/screenshots/` (48 PNG).

| Axis | Values |
| --- | --- |
| Tabs | basic, items, conditions, customers, rewards, funding, limits, simulator |
| Locales | fa (rtl), en (ltr), ru (ltr) |
| Viewports | 1440×900, 390×844 |

Every tab panel mounted in every cell with no horizontal page overflow and no console/page errors. **Limits tab verified for regressions only — not implemented or redesigned.**

### Regression suites

| Suite | Result |
| --- | --- |
| `verify-item-scope-uat03` | 13/13 (the single 500 console entry is deliberate fault injection at `verify-item-scope-uat03.cjs:273`; `unexpectedConsoleErrors=0`) |
| `verify-next-purchase-credit` | 65/65 |
| `verify-loyalty-points` | 56/56 |
| `verify-gift-final-and-shipping` | 27/27 |
| `verify-quantity-40` | 4/4 |
| `verify-tier-precision` | 15/15 |
| `verify-unified-gifts` | 28/28 |

Artifacts under `regression/<suite>/`.

## Patch deviations (verified, mechanical only)

1. Two patch renames (`preview-i18n-fa.ts`, `preview-i18n-en.ts`) are represented as delete+add because the destination content lives in extracted `lib/i18n` files.
2. `promotion-preview-architecture-messages.test.ts` relocated from `lib/i18n/` to `app/admin/promotions/design-preview/` so `test:architecture` discovery wiring includes it.
3. `preview-readonly.tsx`: raw two-letter locale replaced with `legacyResourceLocaleForCulture(locale)` for `formatJalaliDateTime` — typecheck-necessary mechanical fix; fallback semantics unchanged.

No semantic change to the canonical funding resolver, post-cap allocation, integer precision, exact splits, seller derivation, participation fingerprint, fail-closed rules, live simulator, the 19 condition definitions, legacy compatibility, or FA/EN strings.

## Protected hashes (unchanged vs. handoff)

- `src/backend/Host/Tooba.Host.Tests/ArchitectureBoundaryTests.cs` → `9500be3ca4d2c3c20c976bc27533a55089aab25e`
- `src/frontend/package.json` → `a33576ce957ee7d0aaa240c8a14485a65137d51d`

## Honest limitations

- **Official Fast Build ran while Host was down** (`ECONNREFUSED 127.0.0.1:5088` during static generation). `design-preview` is a dynamic (`ƒ`) route — 0 promotion routes in `prerender-manifest.json`, route table lists it as `ƒ` — so nothing was baked with Host-down content. All live browser verification ran afterward against the healthy Host (pid 24172). No second build was performed; nothing is newer than the BUILD_ID.
- **RU fallback**: keys without authored RU resources fall back to explicit shared/English text. The sweep proves no silent FA-for-RU and no fabricated catalog entities, but full RU visual parity is not claimed (as already stated in `OWNER-POST-FUNDING-AQ-HANDOFF/REVIEW.md`).
- 15 FE-SIZE / 23 FE-FOLDER-001 / 9 FE-FOLDER-002 violations remain from the baseline; they predate the candidate and were not weakened.

## Diff hygiene

`git diff --name-status 7168f269f` = 43 modified + 2 deleted = 45 tracked (7 of the 43 are pre-existing foreign dirty `.log` files, 36 are task source). Plus 15 untracked new task source files and this evidence directory. `git diff --check` clean. Foreign dirty `.log` files and foreign untracked artifacts were neither staged nor committed.
