# S08-A evidence index

Source at execution: `20cb5c203d930f4124d04066e0b4eb4e1a29bec2` (fetch-verified equal to
`origin/opencode/iso-agents-002` before any S08-A execution). Branch: `opencode/iso-agents-002`.
Execution date: 2026-12-09. Host `:5088` and Next `:3000` were the pre-existing services; no service,
database, port, image or timeout was added or changed for this gate.

| Artifact | What it proves |
| --- | --- |
| `evidence/tests/host-foundation-runtime-final.trx` | `MerchandisingCampaignFoundationTests` + `MerchandisingCampaignRuntimeTests` → **2/2 passed** on real PostgreSQL 16 (Testcontainers). |
| `evidence/tests/host-affected-final.trx` | Affected Host regression run: total 1494, passed 1396, failed 97, skipped 1. The 97 = 96 pre-existing Architecture guard failures + 1 pre-existing `ProductVariantMatrixTests` assertion failure (see "Pre-existing Host failures" below). |
| `evidence/baseline/matrix-at-source-head-20cb5c203.trx` | `ProductVariantMatrixTests.Matrix_generation_reconcile_readiness_and_category_impact` run against a temporary detached checkout of `20cb5c203` → **1/1 failed**; proves the failure pre-exists on the source HEAD and is not introduced by S08-A edits. |
| `evidence/tests/fe-typecheck-final.log` | `npm run typecheck` (tsc --noEmit) exit 0, no output. |
| `evidence/tests/fe-customer-targeting-final.log` | `test:customer-targeting`: 33/33, 6/6 (condition builder), 14/14 (mount) — all pass. |
| `evidence/tests/fe-grid-final.log` | `test:grid`: 101/101 pass. |
| `evidence/tests/fe-customer-selection-s07-final.log` | `test:customer-selection-s07`: 8/8, 5/5 pass. |
| `evidence/tests/order-tooba_alpha/` | `AdminCustomerSelectionProviderTests.Scoped_count_stream_filter_page_and_admission_match_real_order_population` on `tooba_alpha` with `TOOBA_ORDER_PROVIDER_OPT_IN=CONFIRMED_DEV` → 1/1 passed. |
| `evidence/tests/order-tooba_marketplace/` | Same test on `tooba_marketplace` opt-in → 1/1 passed. |
| `evidence/alpha-500k/` | Alpha edition 500K provider lifecycle: `test.log`, `ca-alpha-500k.trx`, `pg-before.txt`/`pg-after.txt`, `trial-delete*.sql` (bounded `DrainAsync` trial), `recover-residual.sql` + `recover-residual.log` (exact-key cleanup, zero residual). |
| `evidence/marketplace-500k/` | Marketplace edition 500K provider lifecycle: same set plus `drain-members.sql` for member rows removed by the fixture drain. |
| `evidence/rtl/` | Playwright (system Chrome, headless) runs of the design-preview customers section at 1440/768/480/360 for all/dynamic/exclude/picker/picker-selected: `layout-audit.json`, `audit-summary.txt`, screenshots. |
| `recovery/` | Pre-run 500K recovery closure (`RECOVERY-CLOSURE.md`): exact-identity backup, restore verification, recovery and zero-residual verification. |

## Pre-existing Host failures (not introduced by S08-A)

- 96 Architecture guard tests fail on every run at source HEAD. They were not modified by this gate; the
  working-copy diff on `src/backend/Host/Tooba.Host.Tests/Architecture/` was EOL-only (verified with
  `git diff --ignore-cr-at-eol --numstat` → 0 lines) and those files were restored with `git checkout --`.
- `ProductVariantMatrixTests.Matrix_generation_reconcile_readiness_and_category_impact` fails against a
  detached checkout of `20cb5c203` (baseline TRX above). The stale assertion (`Assert.Contains("گزینه‌دار", ...)`)
  entered with branch commit `c2819d8e7` (product variant matrix editor) before S08-A acceptance; the current
  error code is `catalog.attribute.variant_axis.value_kind`. Not waived and not fixed here — a separate
  catalog test-message follow-up.
- `CatalogWorkspaceInactiveAxisDevTests.Inactive_bound_axis_is_rejected_and_same_active_axis_is_accepted` is
  Skipped (opt-in DEV catalog test), not run by default.
