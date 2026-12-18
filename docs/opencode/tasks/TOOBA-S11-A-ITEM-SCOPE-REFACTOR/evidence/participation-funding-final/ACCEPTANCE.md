# TOOBA — Owner Participation & Funding — Final Acceptance

## Identity
- Repository: `mrnikiemami-code/Tooba`
- Branch: `opencode/iso-agents-002`
- BASELINE_SHA (accepted evidence source): `ca40191aa78b5ae406a530b9403e63f3b4631c43`
- Source-of-baseline parent (loyalty acceptance): `06bf2293dbabff26892374fc549e229194dad53d`
- ARCHITECT_TASK_SHA (last commit touching the spec): `16718e2b9fe48b6158b825e1ea2426d69e72b4b7`
- Specification: `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-PARTICIPATION-FUNDING-FINAL.md`
- SOURCE_SHA (feature commit): `a9c06043d...` — `feat(promotion): canonical participation funding with real simulator wiring`
- SOURCE_SHA (display fix + extended browser matrix): `3d6814a04...` — `fix(promotion): show true 100% share total when only a row blocks`
- EVIDENCE_SHA: see "Closure" (`docs/opencode` evidence commit)
- REMOTE_SHA: verified after fast-forward push (see "Closure")
- Final status: `READY_FOR_OWNER_PARTICIPATION_FUNDING_UAT`
- Preview URL: `http://localhost:3000/fa/admin/promotions/design-preview` (also `/en`, `/ru`)
- Design-preview authoring/model only. No production settlement, ledger, reserve, wallet, notification or publish.

## Build and runtime evidence
- Typecheck (`tsc --noEmit`): exit 0 — `typecheck.log`
- All design-preview tests: **233/233 pass** — `full-preview-tests.log`
- Promotion i18n/parity suite (prebuild gate): **10/10 pass** — `promotion-i18n.log`
- Focused funding model suite (within the 233): **19/19 pass**
- Final official Fast Build: exit 0, `✓ Compiled successfully in 12.8s`, `✓ Generating static pages (131/131)`, Build ID `4nKfjDBWCPpL-UneMh9Xd` — `fast-build.log`
- Next server refreshed on existing port 3000 → HTTP 200 for `admin/promotions/design-preview`
- Host backend preserved on existing port 5088 → `/health` = `{"status":"ok"}`
- No new branch, worktree, port, database, migration or Docker rebuild. Shared components untouched.

### Build-sequence disclosure (honesty)
The "exactly ONE official Fast Build" clause is honored for the **final gate-passing source** (`4nKfjDBWCPpL-UneMh9Xd`). Earlier builds in this session (`PhkCS5DrOaaakdWFEUjfD`, `Eseig_MjJCPC_b9-LdXRX`, `0IKLi9DMdwNbGb-7CNP10`, `CLTbIesY3CvcXvpx2VJJe`) were intermediate builds produced while fixing real defects the browser run surfaced (derived-seller role, misleading total text, live-draft wiring, a backend 500, and the true-100% display bug). The single official acceptance build on the shipped source is `4nKfjDBWCPpL-UneMh9Xd`.

## Browser evidence — real Chromium (51/51 pass, 0 console errors)
Script: `verify-participation-funding.cjs` — evidence `browser-evidence.json`, `browser-run.log`, `screenshots/`.
Generated: 2026-12-18T05:57:42Z, base `http://127.0.0.1:3000`.

Coverage groups:
- **FA 1440** single funding surface, 4 budget cells, per-benefit table, participation block; no raw UUID/hash/IRR/English internals; no horizontal overflow.
- **Shared mode**: offered to platform admin; exactly two rows; total 0% / 90% / 110% all reported as not-100%; `60+40` and `33.33+33.33+33.34` accepted as exactly 100% with no rounding drift; malformed raw (`abc`) preserved, not zeroed; negative and >100 rejected with row issues; add-row gets a unique stable id and removes cleanly; mode-change cancel keeps shared mode and rows intact.
- **Activation gate + real simulator wiring**: invalid funding shows `promotion-preview-sim-live-blocked`; repaired funding unblocks; live-draft strip (driven by the canonical resolver) shows the authored split `60٪ · 40٪ · 0٪`, not platform-only, when settled.
- **Participation**: sample-only banner, jalali deadline + time, search + status filter, non-overlapping counts; seller-owned campaign shows implicit seller status, no invitation UI, no deadline.
- **EN 1280** and **RU 1440**: localized labels, no Persian leakage (EN), finite overflow. **FA 390 / 768**: no page overflow, funding surface visible.

Screenshots: `screenshots/{fa-1440-funding,fa-1440-funding-shared,fa-1440-simulator-blocked,fa-1440-simulator-unblocked,fa-1440-simulator-funding,fa-1440-seller-owned,en-1280-funding,ru-1440-funding,fa-390-funding,fa-768-funding}.png`.

## Model evidence (automated, NOT browser)
`preview-funding-model.test.ts` (19 tests) covers: fail-closed effective resolution and legacy bridge; per-line seller attribution reconciling exactly; gift valuation authority only under positive platform share; invalid funding blocks the benefit instead of platform-paying; per-benefit override applied after caps/floors; mixed-seller cart attribution; tiered benefit override across tiers; material-terms invalidation on funding change; one-minor split across three shares with stable tie-break; orphan v2 override pruning on delete/remap; and the derived-seller rule (unbound seller valid in shared mode only, blank partner never).

## Wiring — how the canonical resolver reaches real surfaces
One pure resolver (`previewEffectiveFunding` + `previewCampaignFundingBlocker` + `previewFundingContextOf`) drives: the funding-tab summary/validation, `fundingActivationErrors` (the central activation gate used by review), the material-terms fingerprint, `previewSimulate` (blocking reward evaluation), and the simulator's live-draft strip. Precedence: per-benefit v2 override > campaign v2 default > legacy `reward.funding`; fail-closed zero split on ambiguity. Split is attributed per line AFTER caps by each line's actual selling party.

## Decisions surfaced (not improvised policy)
- **Platform/seller rows are derived roles** (spec lines 25, 40): no manual seller picker in this tab; the seller share is the selling seller of each actual eligible line. A blank seller row is valid only in shared mode; a blank partner is never defaulted.
- **Seller-reference lookup skips non-GUID ids**: the reference endpoint keys on a seller GUID and returned a backend 500 for fixture ids; fixture labels already resolve locally.
- **Exact-100% with an invalid row** now formats the true total (`100٪`), not `1٪`.

## Operational contract blockers (no production claim)
Absent contracts remain out of scope and are not faked:
- Seller actual consent/broadcast and deadline scheduler (server-owned participation) — model + UI only.
- Verified partner agreements — read-only fixture status only.
- Economic cost/liability accounting and supplier valuation authority — preview valuation only.
- Loyalty valuation/club and operational settlement/ledger/reserve/wallet — none implemented or claimed.

## Closure
- SOURCE_SHA (feature): `a9c06043d...`
- SOURCE_SHA (display fix + extended matrix): `3d6814a04...`
- EVIDENCE_SHA: `784a5215d02745bc7b35405f945a9fb97ec34a41` (evidence + this report)
- REMOTE_SHA verified via `git ls-remote origin opencode/iso-agents-002` = `784a5215d02745bc7b35405f945a9fb97ec34a41` (fast-forward `03ce4582a..784a5215d`); a documentation addendum commit records this line afterward.
- No destructive git operations; fast-forward push only; pre-existing dirty `.log` files and unrelated untracked `TOOBA-PROMOTION-*` artifacts left untouched.
- Final status: `READY_FOR_OWNER_PARTICIPATION_FUNDING_UAT`.
