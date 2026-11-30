# Playwright verification — promotion design preview

Independently executed by the orchestrator (not the authoring specialist).

- Date: 2026-11-30
- Server: `next dev` on http://localhost:3010 (NODE_ENV=development), repo `src/frontend`
- Browser: Playwright 1.65.1 headless Chromium (global install at C:/Users/User/.local/npm-global)
- Script: `evidence/playwright-preview-verify.cjs` (re-runnable; exit code 0 requires all checks + zero console errors)
- Result: **23/23 checks passed**, console errors: 0

| Check | Result | Detail |
| --- | --- | --- |
| `desktop-load` | PASS | {"dir": "rtl", "lang": "fa", "scrollW": 1280, "clientW": 1280, "dialogsAtLoad": 0} |
| `screen:campaigns` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:rule-builder` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:rewards` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:tiers` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:simulator` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:funding` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:templates` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `screen:offer-discounts` | PASS | {"scrollW": 1280, "clientW": 1280, "dialogs": 0, "heading": "مدیریت کمپین تخفیف — پیش‌نمایش طراحی"} |
| `templates:35-ids` | PASS | {"found": 35, "missing": []} |
| `template-dialog:open-close` | PASS | {"opened": 1, "closed": 0} |
| `locale:en` | PASS | {"dir": "ltr", "lang": "en", "scrollW": 1280, "clientW": 1280} |
| `locale:fa-back` | PASS | {"dir": "rtl", "lang": "fa", "scrollW": 1280, "clientW": 1280} |
| `rule-builder:add-condition` | PASS | {"before": 1, "after": 2, "scrollW": 1280} |
| `simulator:recomputes-per-cart` | PASS | {"carts": 3, "changed": 3, "hasDiscountText": true} |
| `mobile390:campaigns` | PASS | {"scrollW": 390} |
| `mobile390:rule-builder` | PASS | {"scrollW": 390} |
| `mobile390:rewards` | PASS | {"scrollW": 390} |
| `mobile390:tiers` | PASS | {"scrollW": 390} |
| `mobile390:simulator` | PASS | {"scrollW": 390} |
| `mobile390:funding` | PASS | {"scrollW": 390} |
| `mobile390:templates` | PASS | {"scrollW": 390} |
| `mobile390:offer-discounts` | PASS | {"scrollW": 390} |

## Defect found and fixed during this verification

`preview-templates.tsx` used `open={detail !== null}` where `detail` is `undefined` when no
template is selected (`undefined !== null` is `true`). Consequence, reproduced in Chromium: entering
the Templates screen opened a modal titled «۳۵ الگوی پروموشن» over the catalog, hiding all 35
templates and intercepting navigation. Fixed to `open={detail != null}`; the screenshots-free
assertions above prove 0 open dialogs on every screen and a dialog that opens and closes on demand.

Also verified after the fix: `node --experimental-strip-types --test` 23/23 pass, and
`npx tsc --noEmit` exits 0.
