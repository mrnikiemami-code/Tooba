# S11 operational closure — continuation evidence record (required SHA `1d4284de7`)

Status: **`BLOCKED_WITH_EVIDENCE`** — not all supported S11 operational-closure criteria were delivered
in this continuation; S11 is NOT architect-accepted and S12/S13 are NOT entered. This record supersedes
the earlier `STOP_FOR_ARCHITECT_S11_FINAL_REVIEW` record from the prior continuation.

Branch: `opencode/iso-agents-002`. Required architect SHA: `1d4284de70e568ce6c3027a3c9349225153ba782`
(origin branch SHA before delivery = `1d4284de7…`). The architect commit is preserved. Local HEAD at the
start of this slice was `2c4033f76c4e3b2ece51041b8c61f7fbbbf15a4c` (a foreign local commit
`fix(skills): make .cursor/skills the single canonical copy of graphify`, one commit ahead of origin);
it was preserved as-is, not rewritten. Delivery commit is created on top of it and pushed fast-forward;
final local/remote SHA is reported in the owner report. Date: 2026-12-22 UTC.

Work was performed in the existing worktree only. No new branch, worktree, port, database, infra,
provider/model/budget/skill/Paperclip/runtime setting, and no hook relaxation, registry/receipt edit,
lease repurposing, `.claude/settings*`, `scripts/orchestration/**`, `.tooba-orch/state.json` or events
change. The owner-session `owner grant` command supplied mid-task is owner-terminal only; the worker
refused to execute it and did not forge `.tooba-orch/owner-grant.json`. Source/migration work below
used the still-valid existing owner grant (expires `2026-12-22T01:27:11.118Z`; token not reproduced).

## 1. Closure lanes against `ARCHITECT-FINAL-CLOSURE.md` — honest disposition

| Lane | Scope | Disposition in this continuation |
| --- | --- | --- |
| A | Campaign versioning and real persistence | **NOT COMPLETED in this slice.** Existing contract/revision draft persistence from prior delivery is unchanged and covered by Promotion contract tests; child-ID remap on re-save and immutable-history conflict proof (R01) remain unimplemented. |
| B | Seller participation and consent | **NOT CLOSED.** Confirm path still derives the material fingerprint from client-supplied scope/deadline/currency and resolves eligible sellers from request scope; seller accept remains fail-closed with `ParticipationTermsUnavailable` (decline only). Server-owned consent/scope binding and full population/deadline/opt-out lifecycle (R02) remain open. No silent activation was introduced. |
| C | Partner reference and sale/gift capability | **ARCHITECT FIXES PRESERVED + migration verified.** Architect commit `1d4284de7` (partner identity/non-partner capability uniqueness, offer capability reread) is intact. New Party migration `20261222010000_RestoreNonPartnerCapabilityUniqueness` is applied on both DEV DBs and its partial unique indexes are verified. Prior Offer `SetOfferCapability` command/endpoint remains and Offer tests PASS. Remaining: complete gift-only downstream consumer exclusion proof and live dual-capable Offer update/identity proof (R04 partial). |
| D | Gift and bundle valuation | **NOT CLOSED.** Server-owned valuation approval authority flow (R03) is still not implemented; unapproved client-supplied gift valuations remain fail-closed. Catalog seller-owned bundle endpoint fix is preserved (new route 401 unauthenticated, old admin route 404). Live Offer eligibility/supplier/inventory/concurrency proofs remain open. |
| E | Connect approved forms to real backend | **PARTIAL.** Localized gate-blocker labels (R09) and editor rendering (R08) are preserved. Operational editor coverage is still limited to basic `percentage_off` / `fixed_amount_off` rows and raw values; approved S01–S10 shared numeric/percent/currency/date controls are not fully wired. No redesign, no central modal (`AppGridSelectionDialog`) edits, no browser tests. |
| F | Migration consistency and architecture compliance | **EF DRIFT CLOSED FOR THIS SLICE.** Forward-only Offer and Catalog snapshot reconciliations were added and applied on both DEV DBs; all four EF pending-model checks now PASS. No applied migration was edited, no migration history was rewritten, no table was dropped. FE architecture baseline failures remain unchanged (exact IDs in §5); no guard was relaxed. |

## 2. Architect-review findings R01–R10

| ID | Disposition | Detail |
| --- | --- | --- |
| R01 | **NOT CLOSED** | Server-owned child-ID clone/remap on re-save of loaded confirmed/published drafts, immutable history preservation and stale-conflict proof not implemented in this slice. |
| R02 | **NOT CLOSED** | Canonical consent/scope binding recomputed on transitions and complete seller population/deadline/opt-out/consent lifecycle not implemented. |
| R03 | **NOT CLOSED** | Server-owned valuation approval authority flow not implemented; unapproved valuations remain fail-closed. |
| R04 | **PARTIAL** | `SetOfferCapability` command/validator/handler/endpoint and capability tests remain; Offer suite PASS 152/0/0. Complete downstream sale-only gift exclusion and live-DB dual-capable identity proof remain. |
| R05 | **CLOSED (model reconciliation + DEV apply)** | `20261222000601_S11OfferSnapshotReconciliation` reconciles Offer (`shipping_selection_mode`, `xmin` rowversion without `AddColumn("xmin")`, `offer_shipping_methods` with guarded idempotent SQL); `20261222000618_S11CatalogSnapshotReconciliation` asserts the existing Catalog invariants rather than duplicating raw-SQL-created objects that lack prior Designers. Both applied on both DEV DBs; EF pending-model checks PASS for Party, Promotion, Offer and Catalog. |
| R06 | **CLOSED (source + DEV apply)** | Party history/full-code uniqueness migration `20261222000000_PartnerCodeUniquenessAndHistory` remains applied; architect restoration migration `20261222010000_RestoreNonPartnerCapabilityUniqueness` now applied on both DEV DBs; active-partner partial unique index and non-partner uniqueness index verified in DB. No Party test project exists under `src/backend/Modules/Party`. |
| R07 | **PARTIAL** | Seller-owned `CatalogBundleSellerEndpoints` remains; old admin route removed (probe 404), new seller route mounted (401 unauthenticated). Remaining: live eligibility/supplier/inventory/concurrency policy proofs and choose-N/multi-seller gates. |
| R08 | **PARTIAL** | `campaign-contract-editor.tsx` localized blocker rendering preserved; full approved S01–S10 form/API wiring beyond basic rows remains open. |
| R09 | **PARTIAL** | `lib/i18n/partner-reference-messages.ts` FA/EN/RU localized labels for all 9 GATE-* codes preserved; shared numeric/percent/currency/date controls and labels for raw inputs remain open. |
| R10 | **PARTIAL EVIDENCE** | Fresh executable receipts on frozen source are in §5: contract freeze, AQ boundary, Promotion tests, Offer tests, contract/EF checks, typecheck, i18n, FE architecture baseline compare, DEV migration apply, one final Next build, Marketplace Switch, live HTTP probes. Not run: browser/UI suites and real-PostgreSQL end-to-end behavioral replay (owner-forbidden / not performed). |

## 3. S11.01–S11.12 matrix

| ID | Scope | Status in this continuation |
| --- | --- | --- |
| S11.01 | Campaign contract draft persistence/reload/edit | Prior delivery unchanged; contract tests PASS; R01 re-save concerns remain open. |
| S11.02 | Revision/lifecycle/publish validation | Prior delivery unchanged; optimistic conflict/transitions preserved; no new behavioral replay. |
| S11.03 | Party partner registry (code/name/status/history) | Architect fixes preserved; migrations `20261222000000` and `20261222010000` applied on both DEV DBs; indexes verified. |
| S11.04 | Central partner combobox | Prior delivery + localized blocker labels unchanged. |
| S11.05 | Same Offer identity sale/gift capability | `SetOfferCapability` flow preserved; Offer suite PASS 152/0/0; live authenticated dual-capable proof not run. |
| S11.06 | Authorized gift offers/supplier/inventory facts | Unchanged provider-port/fail-closed behavior; not exercised end-to-end. |
| S11.07 | Gift valuation authority | Unchanged rules; server-owned approval flow open (R03), gate stays closed. |
| S11.08 | Catalog versioned bundle composition; `IOfferBundleLookup` | Seller-owned endpoint / retired admin route preserved; execution still gated; live proofs open. |
| S11.09 | Funding policy, multi-party shares, overrides | Unchanged; owner funding/settlement gates remain fail-closed. |
| S11.10 | Seller participation, consent/exclusion | Unchanged contract layer; accept remains fail-closed; full lifecycle binding open (R02). |
| S11.11 | Conditions/benefits/limits/item/customer scope | Backend validation unchanged; operational editor integration still partial (R08/R09). |
| S11.12 | Remove fixtures from operational paths | Unchanged; operational `/fa/admin/promotions/campaigns` uses real endpoints; isolated preview remains preview-only. |

## 4. Migration history / DEV database evidence (redacted credentials)

Only confirmed DEV databases were touched: `tooba_alpha` and `tooba_marketplace`. No production apply,
no table drop, no migration history rewrite, no blind migration rerun, no applied-migration edit.

- Preserved applied history from prior delivery: `catalog:20261221130000_AddCatalogBundleComposition`,
  `offer:20261221124500_AddOfferGiftCapability`, `party:20261221123000_PartnerRegistryCodeHistory`,
  `promotion:20261221003937_PromotionS11ContractFreeze`, `party:20261222000000_PartnerCodeUniquenessAndHistory`
  on both DEV DBs.
- New forward-only migrations in this slice:
  - `src/backend/Modules/Offer/Tooba.Offer.Infrastructure/Persistence/Migrations/20261222000601_S11OfferSnapshotReconciliation.cs`
    (+ generated Designer and updated `OfferDbContextModelSnapshot.cs`). Guarded idempotent SQL adds
    `offers.shipping_selection_mode`, creates `offer.offer_shipping_methods` with FK/index; no
    `AddColumn("xmin")`; models PostgreSQL system `xmin` as concurrency token.
  - `src/backend/Modules/Catalog/Tooba.Catalog.Infrastructure/Persistence/Migrations/20261222000618_S11CatalogSnapshotReconciliation.cs`
    (+ generated Designer and updated `CatalogDbContextModelSnapshot.cs`). Forward-only invariant
    assertion DO block validates existing template/store tables and product columns instead of
    duplicating raw-SQL-created schema; Down is a no-op `SELECT 1`.
  - Architect migration `20261222010000_RestoreNonPartnerCapabilityUniqueness` was not edited; it
    applied during this slice.
- Existing script `scripts/dev/switch-edition.ps1` flow via fenced runner:
  - Stop managed Host: PASS, receipt `R20261222000722-2dcaaaa4`.
  - Prepare (`-Action Prepare -Edition Marketplace -NoBrowser`): PASS, receipt `R20261222000853-e3922046`,
    `preparedAt 2026-12-22T03:38:53.8329555+03:30`, Host sha256
    `4E83B38356B1283BCB3397C0F9FA2372078B8586834FF9993FB11305113CC6FC`, MigrationRunner sha256
    `6B729591603E688122FC9BBBC367367808FB7A53553B24D6247EB9480CE67ED5`, marketplace OID `180368`.
    Backups in `.tmp-dev-dual-edition/`:
    `tooba_marketplace-9f3a1de91caa4b83a18e31a40c2ffe8b.dump` sha256
    `0A31D365F68455F40C4577BB66E7D814A332611A7871EED05037B1C5722CFB8F`;
    `tooba_alpha-8620e470e7ee4599ab5da377a8dbb19c.dump` sha256
    `6A1A7C6A8CEE31213197DBFB14016237288C732434E3EA27D10F6981D3C62CF0`.
  - Per-schema EF history verified on both `tooba_alpha` and `tooba_marketplace`: receipts
    `R20261222000903-28162487` and `R20261222000904-81d65b4b` both show
    `catalog|20261222000618_S11CatalogSnapshotReconciliation`,
    `offer|20261222000601_S11OfferSnapshotReconciliation`,
    `party|20261222000000_PartnerCodeUniquenessAndHistory`,
    `party|20261222010000_RestoreNonPartnerCapabilityUniqueness`.
  - Party capability indexes verified: receipt `R20261222000905-7edc2b9b` shows
    `ux_party_capabilities_active_partner_code` (unique, `capability_code='partner'`, active) and
    `ix_party_capabilities_party_id_capability_code` (unique, non-`partner` or deactivated).

## 5. Gates, typecheck, EF, build, switch, live probes (exact receipts)

| Gate | Receipt | Result |
| --- | --- | --- |
| S11-CONTRACT-FREEZE — `s11-contract-check.mjs` | `R20261222001015-7cdfd234` | PASS 29/0/0 |
| S11-AQ-BOUNDARY — Host `ArchitectureBoundaryTests` (8 AQ controls) | `R20261222001144-93603e7e` | PASS 8/0/0 |
| S11-PROMOTION-TESTS — `CampaignContract*` + `PromotionArchitectureGuard` | `R20261222001000-7181b629` | PASS 15/0/0 |
| S11-OFFER-TESTS — full `Tooba.Offer.Tests` | `R20261222001015-076f5339` | PASS 152/0/0 |
| S11-FE-TYPECHECK — `tsc --noEmit -p src/frontend/tsconfig.json` | `R20261222001020-15088d35` | PASS exit 0 |
| S11-FE-I18N-TESTS — registry + promotion messages tests | `R20261222001021-0a740980` | PASS 14/0/0 |
| S11-FE-ARCH-GUARDS — `test:architecture` equivalent | `R20261222001149-b7ddd0a7` | **FAIL 8 pass / 3 fail — unchanged legacy baseline only**: `FE-FOLDER-001` (legacy `app/admin/admin-*` files), `FE-FOLDER-002` (legacy `admin-api` exports), `FE-SIZE` (legacy oversized entries). No S11 promotion file; no guard changed. |
| EF pending-model — Party | `R20261222001030-7e153714` | PASS (no pending model changes) |
| EF pending-model — Promotion | `R20261222001037-d86b60a8` | PASS (no pending model changes) |
| EF pending-model — Offer | `R20261222000921-ba38f9c1` | PASS (no pending model changes) |
| EF pending-model — Catalog | `R20261222000930-8a19a5f2` | PASS (no pending model changes) |
| S11-DB-STOP — managed Host stopped | `R20261222000722-2dcaaaa4` | PASS |
| S11-DB-PREPARE — Host+Runner build, backups, DEV migrations | `R20261222000853-e3922046` | PASS |
| S11-NEXT-STOP — previous Next server stopped | `R20261222001218-f385d536` | PASS |
| S11-FE-FINAL-BUILD — one final Next production build | `R20261222001303-58e5f8e8` | PASS exit 0 (40.9 s) |
| S11-NEXT-START — Next production server on :3000 | `R20261222001515-e2b2126f` | PASS (pid 30840) |
| S11-MARKETPLACE-SWITCH — Host :5088 + Next :3000 | `R20261222001547-a35dc8ce` | PASS 22.4 s (Assert-Ready checks) |
| S11-HTTP-SMOKE — Host `/health` | `R20261222001553-1607edbc` | `200` |
| S11-HTTP-SMOKE — Host `/__platform-commerce` | `R20261222001555-c36dfc3d` | `Marketplace`, `dev-marketplace`, `marketplace` |
| S11-HTTP-SMOKE — Next `/fa/admin/promotions/campaigns` | `R20261222001557-fcbbcae3` | `200` |
| S11-ROUTE-PROBE — new `/v1/seller/catalog/bundles/…` unauthenticated | `R20261222001610-51259020` | `401` (mounted; earlier wrong `/api/catalog/seller/offers/bundles` probe `R20261222001559-c84cfbb8` was `404`) |

Actual operational URL: `http://localhost:3000/fa/admin/promotions/campaigns`.

## 6. Explicitly failed / not-run gates and caveats

- **Failed (legacy baseline, unchanged):** `S11-FE-ARCH-GUARDS` `R20261222001149-b7ddd0a7` fails with
  exactly `FE-FOLDER-001`, `FE-FOLDER-002`, `FE-SIZE`; no S11 file involved, no guard relaxed.
- **Not run / not proven:** browser/UI/design suites (owner-forbidden); real-PostgreSQL end-to-end
  behavioral replay for R01–R03/R04/R07 REST flows; full-suite historical baseline; Party has no test
  project; live authenticated dual-capable Offer update; server-owned valuation approval flow; full
  approved-form wiring; end-to-end seller consent accept path (must stay fail-closed meanwhile).
- **Incomplete lanes:** A, B, D remain NOT COMPLETED/CLOSED; E is PARTIAL; R01/R02/R03 remain open and
  R04/R07/R08/R09 remain partial. This is why the final marker is `BLOCKED_WITH_EVIDENCE`, not
  `STOP_FOR_ARCHITECT_S11_FINAL_REVIEW`.

## 7. Remaining explicitly gated capabilities (unchanged, not counted as PASS)

Owner gates stay closed: `GATE-CHOOSE-N`, `GATE-MARGINAL-TIER`, `GATE-COUPON-CODE-POLICY`,
`GATE-COUPON-ORDERING-EXCLUSIVITY`, `GATE-COMPOSITION-CONFLICT`, `GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD`,
`GATE-GIFT-SUPPLY-VALUATION-CONTRACT`, `GATE-CREDIT-REDEMPTION-RELEASE`, `GATE-LOYALTY-PROGRAM-FUNDING`,
`GATE-SHIPPING-QUOTE-SCOPE`, `GATE-BUNDLE-CATALOG-CONTRACT`, `GATE-BUDGET-FUNDING-RESIDUAL-REFUND`,
`GATE-TAX-ORDERING`, `GATE-REFUND-ALLOCATION`, `GATE-PARTICIPATION-LIFECYCLE-EDGES`,
`GATE-PARTNER-MASTER-REGISTRY`. Partner settlement stays fail-closed (`PartnerFundingScopeGate`);
execution/gate capabilities remain closed.

## 8. Git integrity and elapsed time

- Owned paths staged for delivery (explicit paths only; fenced lease + integrate fast-forward; no
  `git add -A`/`.`/`commit -a`, no stash/reset/clean/restore/line-ending normalization):
  - `src/backend/Modules/Offer/Tooba.Offer.Infrastructure/Persistence/Migrations/20261222000601_S11OfferSnapshotReconciliation.cs` (A)
  - `src/backend/Modules/Offer/Tooba.Offer.Infrastructure/Persistence/Migrations/20261222000601_S11OfferSnapshotReconciliation.Designer.cs` (A)
  - `src/backend/Modules/Offer/Tooba.Offer.Infrastructure/Persistence/Migrations/OfferDbContextModelSnapshot.cs` (M)
  - `src/backend/Modules/Catalog/Tooba.Catalog.Infrastructure/Persistence/Migrations/20261222000618_S11CatalogSnapshotReconciliation.cs` (A)
  - `src/backend/Modules/Catalog/Tooba.Catalog.Infrastructure/Persistence/Migrations/20261222000618_S11CatalogSnapshotReconciliation.Designer.cs` (A)
  - `src/backend/Modules/Catalog/Tooba.Catalog.Infrastructure/Persistence/Migrations/CatalogDbContextModelSnapshot.cs` (M)
  - `docs/opencode/tasks/TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE/S11-DIRECT-CLOSURE-STATUS.md` (M, this file)
- Foreign tracked modifications left untouched/unstaged: `.cursor/skills/tooba-architecture-gates/SKILL.md`
  and the 12 pre-existing modified evidence logs/screenshots/walkthrough JSON under
  `docs/opencode/tasks/TOOBA-S08-A`, `TOOBA-S11-A-BENEFITS-V2`, `TOOBA-S11-A-FINAL-UI-PREVIEW`,
  `TOOBA-S11-A-ITEM-SCOPE-REFACTOR`, `TOOBA-S11-A-REMOVE-RULE-LAYER`, `TOOBA-S11-A/evidence`.
- Foreign untracked files left untouched/unstaged: `.claude/settings.local.json.bak-denyrule`;
  `docs/opencode/tasks/TOOBA-PROMOTION-CUSTOMER-TARGETING-UX-PREVIEW/*`;
  `docs/opencode/tasks/TOOBA-PROMOTION-UX-REVIEW-PREVIEW/*`;
  `docs/opencode/tasks/TOOBA-S08-A/evidence/reference-activation/exclude-content-acceptance.json`;
  `docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/evidence/*`; S11 task-folder notes/SQL/scripts
  (`S11-A1-CAMPAIGN-PERSISTENCE.md`, `S11-B1-PARTNER-CONTRACTS.md`, `S11-CONTRACT-FREEZE.md`,
  `20261221010000_PromotionS11ContractFreeze.sql`, `s11-contract-check.mjs`, `s11-contract.json`);
  `scripts/orchestration/tooba-orch.lease.test.mjs`; `.tmp-dev-dual-edition/*`.
- Foreign local commit `2c4033f76` (`fix(skills): make .cursor/skills…`) is preserved; delivery commit
  sits on top and fast-forward push includes it. No history rewrite, force push, or destructive step.
- Elapsed: this slice's receipts span `2026-12-22T00:07:22Z` through `2026-12-22T00:16:10Z`; source
  reconciliation/migration preparation occurred immediately before that, and documentation/commit/push
  follows. Elapsed for this slice is approximately 15 minutes; earlier interrupted continuation windows
  under the prior grant are not aggregated into a single claimed duration.

**Final status: `BLOCKED_WITH_EVIDENCE`** — Lane F EF reconciliation is applied and verified on both DEV
DBs and all focused gates/typecheck/build/switch probes above are recorded, but Lanes A, B, D and
parts of C/E remain genuinely unclosed. Awaiting independent architect audit. No S12/S13 work.
