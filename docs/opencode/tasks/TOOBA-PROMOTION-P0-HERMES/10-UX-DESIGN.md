# 10 — UX design preview

Reviewable preview, not production implementation. Everything below is verified in a real browser
(see `evidence/PLAYWRIGHT-VERIFICATION.md`).

## Where it is

`src/frontend/app/admin/promotions/design-preview/`

Route: `/admin/promotions/design-preview` — served **only** by a running dev/build of this workspace.
It sits inside the existing authenticated admin shell (`app/admin/layout.tsx` + `AdminShell`) and
adds no new auth gate. It reads no server data, holds no credential, calls no API, and persists
nothing. The live `/admin/promotions` page and the offer detail page are untouched.

## Precedent followed

`src/frontend/app/admin/shipping-services/design-preview/` — the repository's existing design-preview
convention: a route-local directory with `page.tsx`, a screen shell, a `preview-i18n.ts`, explicit
fixtures, a pure model, and a model test. This preview mirrors that structure rather than inventing one.

## Screens (all reachable from one switcher)

| Screen | Persian label | What it demonstrates |
| --- | --- | --- |
| Campaigns | کمپین‌ها | list with status, validity window, funding indicator, budget/quota indicator |
| Rule Builder | سازندهٔ قاعده | nested AND/OR/NOT condition tree; add, remove, wrap in NOT; typed leaf editors per fact family |
| Rewards | پاداش‌ها | **multiple** typed rewards on one promotion, each with its own cap and funding split |
| Tiers | پله‌ها | quantity tiers and spend ranges, with the winning tier highlighted |
| Simulator | شبیه‌ساز | pick a cart fixture, see which promotions fire, per-line benefit, funding split, and explicit rejection reasons |
| Funding & Limits | تأمین و سقف‌ها | platform/seller/partner split editing and budget/quota configuration |
| Templates | الگوها (۳۵) | the 35 pattern templates as pickable starting configurations, grouped by family, `P0-01`…`P0-35` |
| Offer Discounts tab | تخفیف پیشنهاد | the proposed tab for the existing admin offer detail surface |

## Design system reuse

`Badge`, `Button`, `Card`, `Checkbox`, `Dialog`, `EmptyState`, `Field`, `Input`, `MoneyDisplay`, `Select`
from `src/frontend/design-system`. Token classes only (`bg-surface`, `bg-surface-elevated`,
`border-border`, `text-muted`, `bg-secondary`, `rounded-ds`). No new dependency, no parallel system.
Genuinely new pieces are local `preview-*` components (funding bars, a checkbox group wrapper, tier
and simulator sub-panels) and none were added to `design-system/`.

## Language and direction

- Persian is the default; English is a full second dictionary with key parity, asserted by test.
- Direction comes from the **database-backed language registry rows** (`parseRegistryLanguages`,
  `direction` field), not from the locale code — there is no parallel locale registry.
- True RTL: `dir="rtl"` on the surface, logical properties throughout (`ps-*`, `pe-*`, `border-s`,
  `text-start`), and `dir="ltr"` islands for identifiers, axes, codes and money where Latin order
  matters.

## Responsive behaviour

The rule builder stays usable at 390px in a stacked layout rather than a horizontally scrolling tree.
Verified: `documentElement.scrollWidth <= 390` on all 8 screens at 390×844, and no overflow at 1280px.

## Honesty in the UI

The preview states in-product that it is a fixture-only preview, that nothing is saved, and that the
simulation is computed in memory. There is no fake persistence and no fabricated backend.

## Defect found and fixed

Entering the Templates screen opened a modal over the catalog, hiding all 35 templates and blocking
navigation. Cause: `open={detail !== null}` where `detail` is `undefined` when nothing is selected
(`undefined !== null` is `true`). Fixed to `open={detail != null}`. Re-verified after the fix: zero
open dialogs on all 8 screens at load, and a template dialog that opens on demand and closes.

## Open review questions for the owner

1. Is the campaign-list information density right for the operator's daily use?
2. Does the rule-builder decomposition match how merchandisers actually think, or should templates be
   the primary entry and the tree the advanced path?
3. Should the simulator show funding split by default, or only for admin/finance roles?
4. Confirm whether an Offer Discounts tab should exist at all (see
   `09-DECISION-CLOSURE-REGISTER.md` row 14 — no such tab exists today).
