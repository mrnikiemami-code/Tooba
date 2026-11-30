# FINAL DESIGN — VERIFICATION RECORD (FD06–FD19)

**Architect candidate:** `19af3c6e68930cd544032e2ad7ea5510882d18ca` · **Branch:** `opencode/iso-agents-002`
**Served build:** `BUILD_ID m8iD2T-w1SEx7qWshknyW` (see §7 — Next assigns a random id per build) · **Ports:** `:3000` (this worktree) and `:5088` only.
**No screenshots. No new port, branch, worktree, database or Host.** Every result below is a real command
output from this session; anything not executed is marked **NOT_RUN** and nothing is inferred from it.

---

## 1. Executed evidence

| Check | Command | Result |
| --- | --- | --- |
| Typecheck | `npx tsc --noEmit` | **exit 0**, no diagnostics |
| Model tests | `npx tsx …/preview-model.test.ts` | **34/34 pass, 0 fail** |
| Production build | `env -u NODE_ENV npx next build` | **BUILD_EXIT=0**, `BUILD_ID m8iD2T-w1SEx7qWshknyW` |
| Architecture guards | `npm run test:architecture` | **FAIL — 28 violations, all pre-existing** (see §2) |
| OpenSpec strict | `npx openspec validate promotion-composable-engine-p0 --strict` | `Change 'promotion-composable-engine-p0' is valid`, exit 0 |
| Preview (real Chromium) | `node final-design/playwright-final-design.cjs` | **13/13 PASS, 0 console errors** |
| R3A search retest | `node ux-r3a/playwright-r3a-search-retest.cjs` | **PASS** `before=8 after=0 restored=8`, `errors=[]` |

### 1.1 Playwright, case by case (1440×900, Persian/RTL)

| Case | Result | Observed |
| --- | --- | --- |
| FD06-RTL | PASS | `preview dir=rtl` |
| FD07-SEVEN-TABS | PASS | `basic, scope, rule-builder, rewards, funding, limits, simulator` — exactly seven, in order |
| FD07-LABELS | PASS | `["اطلاعات پایه","دامنه","سازندهٔ قاعده","پاداش‌ها","تأمین مالی","سقف‌ها","شبیه‌ساز"]` |
| FD13-SCOPE | PASS | exclusions round-trip `offer-2, offer-3` |
| FD13-PROTECTION | PASS | protection control present |
| FD10-BENEFITS | PASS | reward editor + add-reward present (benefits tab) |
| FD11-TIERS | PASS | tier editor renders beside rewards (one tab, not two) |
| FD12-LIMITS-SECTION | PASS | limits tab shows `#limit-total`, hides `#limit-budget` |
| FD12-FUNDING-SECTION | PASS | funding tab shows `#limit-budget`, hides `#limit-total` |
| FD16-SIMULATOR | PASS | simulator renders a result (`1160` chars) |
| FD09-CONDITIONS | PASS | rule builder renders (`530` chars) |
| FD07-35-PATTERNS | PASS | **35/35** canonical ids visible in the template screen |
| FD18-CONSOLE | PASS | `console errors=0` |

Result file: `evidence/final-design-preview-result.json`.

---

## 2. Architecture guard failure — pre-existing, measured, not hidden

`npm run test:architecture` fails. To determine whether **I** caused it, I stashed only
`src/frontend/app/admin/promotions/design-preview` and re-ran the guard on the untouched base:

| Run | Violations | Preview files in the list |
| --- | --- | --- |
| Base (my changes stashed) | **28** | `preview-i18n.ts: 1126 > 800`, `preview-model.ts: 1607 > 800` |
| With my changes | **28** | `preview-i18n.ts: 1144 > 800`, `preview-model.ts: 1855 > 800` |

**Zero new violations.** The two preview files were already over the 800-line threshold before this task,
and the repo carries 26 further unrelated oversized files (`storefront-shipping.tsx: 1427`,
`StoryManagementScreen.tsx: 3541`, …). I did not weaken the guard, exclude myself from it, or edit it —
fixing it requires splitting those files, which is outside a design task and outside my mandate.

The architect's instruction "route-local preview-model.ts ~1,600 LOC is not exempt by assertion — compare
actual guard and baseline" is satisfied by the measurement above: the file is **1 855** lines now, was
**1 607** before, and was already non-compliant at base.

---

## 3. What changed in the preview (all route-local, no production code)

| File | Change |
| --- | --- |
| `preview-model.ts` | tri-state `PreviewTruth` + Kleene `All/Any/Not`; typed eval scopes (`cart, line, lineAny, lineAll, shippingGroup, giftSet`) with per-line facts; tier rows with explicit lower/upper bounds, `includeMax`, multiple benefits and `all-units`/`marginal` modes; selector `condition` target plus `excludeIds`; nine-benefit family mapping; campaign `scope` |
| `preview-scope.tsx` | **new** — seller scope, protection flag, excluded offers |
| `preview-funding.tsx` | `section` prop so **funding** and **limits** are two tabs over one model instead of one mixed panel |
| `design-preview-screen.tsx` | seven owner tabs; benefits = rewards + tiers; scope and limits panels wired |
| `preview-reward-editor.tsx` | `condition` target kind (reuses the rule engine) |
| `preview-i18n.ts` | `navScope`, `navLimits`, `targetCondition`, scope strings — fa/en parity kept |
| `preview-model.test.ts` | 34 tests (was 23): unknown/negation/quantifiers, tier bounds 29/30/39/40/41, multi-benefit summing, marginal vs all-units, overlap detection, exclusions, condition target, nine families, FD12 money oracle |

No production domain, migration, Host, OpenCode rule/agent/config change; `main` untouched.

---

## 4. FD01–FD19 status — actual, not aspirational

| Case | Status | What is real | What is not |
| --- | --- | --- | --- |
| FD01 | **DESIGN** | registry→provider→resource→API→UI chain traced in `FINAL-DOMAIN-DESIGN.md §5` | no runtime proof of the chain |
| FD02 | **DESIGN** | CommerceContext/tenant correction (string `TenantId`, Marketplace null) | — |
| FD03 | **DESIGN** | contract placement Decision B (`Contracts.Checkout`, `Checkout/V2`) | physical verification NOT_RUN |
| FD04 | **DESIGN** | 28-operation use-case map, each typed | no endpoint implemented |
| FD05 | **DESIGN** | transaction ownership corrected; fail-closed permission rule | — |
| FD06 | **PARTIAL** | seven tabs, labels, RTL, **search Enter/Escape proven** (8→0→8) | sort/filter/paging NOT_RUN (the retest script says so itself) |
| FD07 | **PARTIAL** | seven tabs + 35 patterns in browser | "two independent rules" per campaign NOT in the preview (single condition tree) |
| FD08 | **PARTIAL** | selection/exclusion/condition-target tested in the model | 500 000-target logical scope NOT_RUN |
| FD09 | **PASS (model)** | truth tables incl. `Not(unknown)=unknown`, quantified mixed facts, empty-scope fail-closed | browser-level add/remove of nested NOT not exercised |
| FD10 | **PARTIAL** | nine families proven by test; `referral` maps to `null` | **`gift-choice` has no preview reward kind** — real gap |
| FD11 | **PARTIAL** | 29/30/39/40/41 bounds, multi-benefit, marginal — model proven | the tier **editor UI does not yet expose the upper bound/inclusivity** |
| FD12 | **PASS (model)** | 3 500 000 → 700 000 → 525 000/175 000, sums exact | shared-pool funding mode not implemented in preview |
| FD13 | **PASS** | exclusions win; condition target; protection flag | — |
| FD14 | **DESIGN** | workload manifest + mechanisms in `§8` | **no load run, no SLO met, no EXPLAIN** |
| FD15 | **PARTIAL** | 35 templates enumerated and seeded | per-pattern independent expected outputs NOT_RUN |
| FD16 | **PARTIAL** | Offer Discounts tab renders with campaign list | not tied to live Offer source (preview fixture) |
| FD17 | **PARTIAL** | 1440×900 fa RTL, no console errors | 1024/390 matrix NOT_RUN this round |
| FD18 | **PASS (for what ran)** | no skipped case hidden; guard baseline measured; served build identity recorded | — |
| FD19 | **PASS** | diff + evidence index below | — |

**Nothing in this table is inferred.** Cases marked PARTIAL are partial because a specific, named piece was
not executed — not because the evidence was inconvenient.

---

## 5. Unresolved owner policies (repeat of the standing list)

1. B2B/Pricing precedence. 2. Coupon generation/entropy/rate limits. 3. Manual admin adjustment in/out of
release 1. 4. Tax-exclusive adjustment ownership. 5. Refund allocation rule. 6. Payment-method promotion
(disabled until approved). 7. Shipping-charge authority (Fulfillment composes, Promotion discounts).
8. Configured stacking vs best-of and tie behaviour. 9. Offer Discounts tab: display-only vs authorized
authoring. 10. Loyalty/Referral remain **P2** and cannot be invented in P1.

Engineering is blocked on 1, 5, 8 and 9 for any implementation of dependent behaviour.

---

## 6. Evidence index (FD19)

| Artifact | Path |
| --- | --- |
| Domain/architecture design | `final-design/FINAL-DOMAIN-DESIGN.md` |
| This verification record | `final-design/FINAL-DESIGN-VERIFICATION.md` |
| Playwright verifier | `final-design/playwright-final-design.cjs` |
| Playwright result JSON | `final-design/evidence/final-design-preview-result.json` |
| Model tests | `src/frontend/app/admin/promotions/design-preview/preview-model.test.ts` |
| Preview route | `src/frontend/app/admin/promotions/design-preview/` |
| R3A search retest (re-run, PASS) | `ux-r3a/playwright-r3a-search-retest.cjs` |
| OpenSpec change | `openspec/changes/promotion-composable-engine-p0/` |

**OpenSpec reconciliation is NOT done:** the change validates strictly, but its `design.md` still reflects
the pre-correction tenant/contract wording. The architect's decision 9 requires reconciling it before
design approval; I did not silently rewrite a spec whose content the architect has not yet ratified.

## 7. Build identity — correction, not a silent fix

The first evidence run recorded `BUILD_ID 6IT8MXr5XEKNzDDFjUWlp`. That build **and** the committed evidence
were valid, but two incidents make the id fragile as a reference:

1. **A concurrent-build race.** At one point two `next build` processes overlapped, and one of them died with
   `MODULE_NOT_FOUND` on `next/dist/export/index.js` (`BUILD_EXIT=1`). That is a toolchain artifact of two
   builds sharing `.next`, not a source error: `node_modules/next` verifies intact and an immediate
   sequential rebuild succeeded.
2. **`BUILD_ID` is not a content hash.** Next generates a random id per build (no `generateBuildId`
   override in this repo), so two successful builds of identical source produce different ids.

**What I did about it:** stopped the server, ran one clean sequential build (`BUILD_EXIT=0`,
`m8iD2T-w1SEx7qWshknyW`), restarted `:3000` on it, and re-ran the full Playwright suite: **13/13 PASS, 0
console errors, 35/35 patterns**. The committed evidence JSON now carries the clean-build id and the same
13/13 result. The earlier id remains in git history in the commit message — corrected here rather than
rewritten, because rewriting pushed history would require a force-push.

**Operational note for the architect:** never run two `next build` processes against the same `.next`
concurrently; it produces a spurious `MODULE_NOT_FOUND` and can leave stale route fragments.

**STOP_FOR_ARCHITECT.**
