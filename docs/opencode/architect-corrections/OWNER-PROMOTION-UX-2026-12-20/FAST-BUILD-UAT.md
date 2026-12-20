# Owner UX correction — existing DEV Fast Build / UAT
Executor: owner-authorized local build worker only. Architect uses GitHub, not the owner's machine.
Fetch the delivered branch `opencode/iso-agents-002`; verify the delivered commit is an ancestor of HEAD and preserve subsequent owner work. Existing worktree, database, Host :5088, Next :3000. No new branch, worktree, port, DB, Docker image or unrelated source changes.

1. Run the existing repository architecture guard (`npm run test:architecture` at its documented location); do not relax its rules or baselines. Run frontend typecheck and existing official Fast Build procedure. Report actual exit codes, delivered SHA and served build ID. Keep Host healthy; restart only the existing Next instance.
2. Run model and localization tests from src/frontend:
   `node --experimental-strip-types --test app/admin/promotions/design-preview/*.test.ts lib/i18n/promotion*.test.ts lib/i18n/registry-locale-model.test.ts lib/i18n/money-input.test.ts`
3. Verify the real preview at /fa/admin/promotions/design-preview, /en and /ru; repeat key flows at mobile 390px. Use the screenshots and requirements below. Do not substitute source inspection for actual browser actions.

| Gate | Browser acceptance |
|---|---|
| R01 | Owner appears once. Marketplace admin can explicitly select platform or seller; locked seller context cannot switch. Conservative combination default retained. Plain copy; no premature technical validation on blank draft; Save/Review still block invalid drafts. |
| R02 | Bundle choice shows names, not fabricated prices; no duplicate market condition in new choices, legacy conditions still interpretable. Sale-price bounds accept/group locale digits. Confirm no live bundle Offer claim. |
| R03 | Platform terminology consistent; fixed once/per-unit actions do not display irrelevant combination errors; existing invalid combination configuration still blocks. |
| R04 | Type 12345 in quantity/amount tier fields, verify Persian grouping and digit direction; fractional precision preserved where eligible, invalid precision/bounds rejected. |
| R05 | Complete borders, tier caps visually grouped with parent, wide monetary fields, seller exceptions explicit and separated from amount. Error and clear/reopen behavior unchanged. |
| R06 | Simulator sample basket/inputs editable, current draft evaluation updates after basket/campaign change, no static scenario result or raw IDs, localized result/reason; invalid limits or unknown selection/facts fail closed, no invented discounts, seller response controls preserved. |

Report PASS/FAIL/NOT_RUN per gate with screenshots, actual build/guard/test results. Stop for the owner's visual review; no next implementation task. Only minimal build-blocker repairs on the same branch if authorized; commit and push any repair/evidence and report the exact remote SHA. Production/live bundle multi-offer integration is not part of this preview correction.
