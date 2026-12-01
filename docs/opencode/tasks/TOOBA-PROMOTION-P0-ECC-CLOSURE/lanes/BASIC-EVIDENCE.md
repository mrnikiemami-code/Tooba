# Basic Information tab — owner-design verification evidence

Scope: Basic Information tab only. Base/architect commit `79f34260a545481c26ed57412e425c9204002c2f`; owner design `OWNER-TAB-DESIGN.md`. Design preview only; no production Domain/Host/DB/port/branch/guard change.

## Basic corrections verified
- Owner/scope separation: owner edits only `ownerSellerId`; scope seller selection is untouched (`scope-mode-all` after owner change). Preview-only context seam `?previewOwner=single-store|marketplace-seller|marketplace-admin` exercises the three owner presentations without production auth/edition wiring.
- Currency lookup: Basic reads the existing admin offers currency reference via `loadAdminOfferCurrencies`; picker ready with real options (IRR present), no free-text code or fabricated link; non-IRR simulation still fails closed for the IRR sample cart.
- Dates: FA uses the shared Jalali control; EN uses native `datetime-local`; setting EN 2026-12-10 10:30 survives the FA↔EN switch (`date-roundtrip-start` = same value); canonical ISO state retained.
- Layout: name + adjacent status/version row; currency/owner row; matched dates; full-width description; no clipping; no horizontal overflow at 1024/390; one column at 390.
- Activation method is removed from Basic per owner instruction; relocation to another tab is pending and not implemented in this Basic-only change.
- Draft/version/publication design: new draft v1; review action only shows the publication gate and keeps v1; save-draft adds the named campaign to preview memory; no publication or version increment occurs in P0.
- Coupon and rules: absent from Basic (`no-rules-basic`, `no-add-rule-basic`, `no-coupon-basic`); rules remain functional in the condition context (add/rename, two rules retained); returning to Basic does not show them and does not lose them. Coupon code remains model/condition data; its activation-method entry point is removed from Basic pending the owner's relocation design.

## Commands and results
- `npm run typecheck`: PASS (exit 0).
- `node --experimental-strip-types --test app/admin/promotions/design-preview/preview-model-*.test.ts`: 60/60 PASS.
- `openspec validate promotion-composable-engine-p0 --strict`: valid.
- `npm run test:architecture`: pre-existing 26 actual/0 expected failures only; no design-preview size/folder violation.
- `npm run build` (Next): PASS; served preview uses the current `.next/BUILD_ID`.
- `node docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/lanes/basic-playwright.cjs`: PASS, 44 checks; result `lanes/basic-playwright-result.json`, log `lanes/basic-playwright.log`.
- Preview restarted on port 3000 with the new build (PID from current listener); Host 5088 unchanged.

## Remaining blockers (Basic scope)
- Production publication/revision increment, active-version immutability and backend ownership authorization are target design only; P0 preview does not implement them.
- Real edition/auth context is not wired; the preview context seam is verification-only, not production authority.
- Other tabs were not reviewed under this receipt; the full 119-case matrix is not claimed by this Basic evidence.
- Owner UAT pending.
