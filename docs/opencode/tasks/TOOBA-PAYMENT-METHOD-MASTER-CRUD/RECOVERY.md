# TOOBA-PAYMENT-METHOD-MASTER-CRUD — recovery / handoff

## Current state

- Candidate branch: `opencode/iso-agents-002` (worktree preserved; commit SHA recorded in the final chat block).
- Existing managed DEV Host on 5088 and Next on 3000; SingleStore (`tooba_alpha`) restored for preview after Marketplace verification.
- Payment migration current: `20261202090000_AddPaymentMethodReference` on both `tooba_alpha` and `tooba_marketplace`, 0 pending.
- Prepared candidate SHA, runner SHA, PostgreSQL system ID, Marketplace OID and restorable backups are recorded in `migration-prepared.json`.
- Backups remain local in `.tmp-dev-dual-edition/` (outside Git); do not delete while recovering.

## What changed

- `src/backend/Modules/Payment/Tooba.Payment.Domain`: `PaymentMethod`, `PaymentMethodTranslation`, `PaymentMethodType`.
- `src/backend/Modules/Payment/Tooba.Payment.Infrastructure`: Payment EF mapping, migration, `PaymentMethodStore`, DI registration.
- `src/backend/Modules/Payment/Tooba.Payment.Application`: admin CQRS/validators/ports and storefront active-method projection.
- `src/backend/Modules/Payment/Tooba.Payment.Endpoints`: `/v1/admin/payment-methods` CRUD routes.
- `src/frontend/app/admin`: payment-method API client, settings CRUD UI and settings tab.
- `src/frontend/app/payment` path consumes the unchanged storefront method projection contract.
- OpenSpec `payment-method-master-crud`; architecture `11-payment.md` §M1.

## Recovery actions

1. Inspect `git status`, `git log -1`, `payment-tests.log` and `payment-methods-playwright-result.json`.
2. If the Host is unhealthy, use `scripts/dev/switch-edition.ps1 -Action Status`, then `-Action Switch -Edition SingleStore` (no rebuild) or restore via the recorded backups with the canonical DB procedure.
3. If Marketplace Admin settings is needed, fix the pre-existing Marketplace operator-profile `admin.invalid-response` separately; do not weaken the Payment authorizer or settings gate.
4. Do not create a new Host/DB or run a parallel migration path.
5. Do not delete `.tmp-dev-dual-edition/*.dump` or `prepared.json` before architect review.

## Known residual

- Marketplace Admin UI blocked by the central profile mapper because Marketplace `/v1/admin/operator/profile` returns an empty displayName; Marketplace CRUD API is verified and authorization was not bypassed.
- Storefront uses the central registry language id to project localized labels with `Name` fallback.
- Full eight-AQ independent Architect review is not claimed by this worker PASS.


