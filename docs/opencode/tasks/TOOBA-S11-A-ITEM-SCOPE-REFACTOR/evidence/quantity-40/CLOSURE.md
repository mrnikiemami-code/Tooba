# TOOBA — Quantity Condition 40 Products / 10-Row Pages — Fast Build Verification

- Required architect SHA: `032cb5a9a56cf30438fea2d549f39ae265e13dde` (fast-forwarded; verified ancestor of delivery)
- Branch: `opencode/iso-agents-002`
- Frontend build: `pm-LW49olu-panGiGVGxf` (fast official build + refreshed Next `:3000`; Host `:5088` healthy)
- Status: **READY_FOR_OWNER_QUANTITY_40_RETEST**
- No application source was changed in this task; shared components untouched (architect delivery verified as-is).

## Verification results (actual Chromium)

| Check | Result | Evidence |
|---|---|---|
| TypeScript typecheck | PASS (clean) | `typecheck.log` |
| Focused quantity-condition tests | PASS 7/7 (availability 0/1/40/41, 40 rows 10/page, sync, legacy repair, per-product evaluation, targeting invalidation) | `quantity-tests.log` |
| 21 products (20 page 1 + 1 page 2 via product picker) | PASS — 3 pages of 10/10/1 rows, pager `صفحهٔ 1 از 3` → `3 از 3`, values localized `۲`, `۳`, `۴` and preserved across page navigation | `browser-evidence.json` Q40-21-*; `screenshots/qty-21-page1-fa-1440.png`, `qty-21-page3-fa-1440.png` |
| 40 products (all 40 published products) | PASS — 4 pages of 10 rows (`صفحهٔ 1 از 4` → `4 از 4`), prior quantities preserved after scope change, page 4 value entered and page 1 value preserved on return | Q40-40-*; `screenshots/qty-40-page1-fa-1440.png`, `qty-40-page4-fa-1440.png` |
| Full-width table | PASS — table width 992px / container 992px (ratio 1.0), `w-full` class present at both 21 and 40 rows | Q40-21/40 detail |
| Pagination control rendered | PASS | Q40-pagination-visible-4-pages |
| 41 products (dynamic brand Adidas) | PASS — condition becomes unavailable: add option hidden, existing rows blocked with central message, review blocks; returning to 40-product direct scope restores page and quantity `۲` | Q40-41-*; `screenshots/qty-41-blocked-fa-1440.png` |
| Console errors | 0 | `browser-evidence.json` |
| Locked shared components | zero diff (no source edits in this task) | git status |

## Commands executed

- `git fetch origin && git merge --ff-only origin/opencode/iso-agents-002`
- `npx tsc --noEmit` (exit 0)
- `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-quantity-condition.test.ts` (7 passed)
- `npm run build` (success, build `pm-LW49olu-panGiGVGxf`)
- Next restarted on existing port 3000; Host health `{"status":"ok"}`
- `node verify-quantity-40.cjs` (4/4 checks pass, 0 console errors)

## Remaining limitations

Unchanged from prior closure: 500K live scale, seller participation pagination, authoritative bundle catalog, durable campaign persistence and production checkout/settlement are outside this preview task.
