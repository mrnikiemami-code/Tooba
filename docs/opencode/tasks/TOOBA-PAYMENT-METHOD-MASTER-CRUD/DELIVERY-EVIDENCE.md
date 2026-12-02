# TOOBA-PAYMENT-METHOD-MASTER-CRUD — delivery evidence

Status: **PASS for implemented reference/CRUD/storefront/Admin path**, with the Marketplace Admin-settings profile limitation recorded below. Worker PASS is not Architect ACCEPT.

## Implemented

- Payment Domain: `PaymentMethod`, `PaymentMethodTranslation`, closed `PaymentMethodType`, audit timestamps, immutable code, optional accounting code, translation uniqueness.
- Payment Infrastructure: EF mapping, `xmin` concurrency, forward migration + seed, `IPaymentMethodStore`.
- Payment Application/Endpoints: admin list/get/create/update/delete CQRS, FluentValidation, typed errors/resources, admin authorization.
- Storefront: active reference rows now drive `GET /v1/storefront/payment-methods`, preserving stable `gateway`/`manual` provider codes and the existing wallet/checkout path.
- Admin UI: existing settings navigation → «روش‌های پرداخت» tab; AppDataGrid, create/edit form, optional accounting code, active/sort, language translation fields, success/error notifications, RTL and mobile layout.
- OpenSpec change `openspec/changes/payment-method-master-crud`; architecture update `docs/architecture/11-payment.md` §M1.
- Translation create/list was exercised with real `fa-IR` and `en-US` language IDs and returned both localized rows; the test row was deleted afterwards.

## Commands actually run

| Check | Result | Evidence |
|---|---|---|
| `dotnet test ...Tooba.Payment.Tests.csproj` | PASS 165/165 | `payment-tests.log` |
| Frontend `npm run typecheck` | PASS | console |
| Frontend `npm run build` | PASS | `frontend-build.log` |
| Frontend `npm run test:architecture` | PASS expected 0; actual 26 pre-existing, no new payment growth after settings-page compression | `frontend-architecture.log` |
| `openspec validate payment-method-master-crud --strict` | valid | `openspec-validate.log` |
| `switch-edition.ps1 -Action Prepare` | PASS; Payment current `20261202090000_AddPaymentMethodReference` on `tooba_alpha` and `tooba_marketplace`; 0 pending | `migration-evidence.txt`, `migration-prepared.json` |
| Admin/storefront API (SingleStore) | 3 seeded rows; storefront gateway+manual; system delete 409; create/update/delete 204 | `api-evidence.txt` |
| Admin/storefront API (Marketplace) | 3 seeded rows; storefront gateway+manual; system delete 409 | `marketplace-api-evidence.txt` |
| Inactive method behavior | deactivated manual removed from storefront; restored afterwards | terminal run captured in delivery session |
| Admin UI Playwright (SingleStore) | PASS 8/8: grid, create, edit, delete, accounting optional, mobile/no overflow, no page errors | `payment-methods-playwright-result.json` |
| Admin UI Playwright (Marketplace) | BLOCKED by existing `admin.invalid-response` on Marketplace operator profile before settings tabs render; Marketplace API path still passed | `payment-methods-playwright-marketplace-result.json`, `payment-methods-playwright-marketplace.log` |

## Runtime

- SingleStore Host active on 5088; Next 3000 serving current frontend build.
- Marketplace was switched in, API-verified, then SingleStore restored for owner-facing preview.
- Backups and prepared identity are in `.tmp-dev-dual-edition`; exact hashes/paths recorded in `migration-prepared.json`.

## Remaining limitations / blockers

- Marketplace Admin settings UI is blocked by the pre-existing central profile mapper: `/v1/admin/operator/profile` returns 200 with empty `displayName`, which maps to `admin.invalid-response` before tabs render. This is not a Payment authorization/method failure and was not bypassed. Payment-method Admin **API** is verified on Marketplace; the UI component itself is edition-agnostic and verified on SingleStore.
- Translation names are persisted/re-read by Admin. Storefront resolves the registry language translation first and falls back to `Name`; it also returns legacy FA label fields plus the method-reference `label/description` and `walletLabel` fields. No provider adapter is created by a reference row.
- The Payment method reference does not replace provider/gateway configuration. Payment hold overrides remain keyed by provider code by design.
- Historical orders/payments continue to store provider-code snapshots; inactive reference rows do not erase history.
- A broad repository-wide selector audit beyond checkout/storefront, admin hold-policy provider overrides, order history display and design-preview fixtures was not exhaustively rewritten; no production selector was removed.



