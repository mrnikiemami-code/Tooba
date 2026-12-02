# TOOBA-PAYMENT-METHOD-MASTER-CRUD — architecture plan

## Route map

| Surface | Path | Authority |
|---|---|---|
| Admin settings UI | `/fa/admin/settings` → `admin-settings-tab-paymentMethods` | Existing Admin shell/session |
| Admin read | `GET /v1/admin/payment-methods?includeInactive=true` | `IPaymentAdminAuthorizer` fail-closed |
| Admin read one | `GET /v1/admin/payment-methods/{id}` | same |
| Admin create | `POST /v1/admin/payment-methods` → `CreatePaymentMethodCommand` | same + FluentValidation |
| Admin update | `PUT /v1/admin/payment-methods/{id}` → `UpdatePaymentMethodCommand` (code immutable) | same |
| Admin delete | `DELETE /v1/admin/payment-methods/{id}` → `DeletePaymentMethodCommand` | same + system/dependency check |
| Storefront selector | `GET /v1/storefront/payment-methods` → `ListStorefrontPaymentMethodsQuery` → `StorefrontPaymentOrchestrator.ListPaymentMethodsAsync` | Payment owner |
| Persistence | `payment.payment_methods`, `payment.payment_method_translations` | `PaymentDbContext`; no foreign DbContext |

## Ownership and contracts

- Payment Domain owns `PaymentMethod` and `PaymentMethodTranslation`.
- Payment Application owns CQRS handlers, the `IPaymentMethodStore` seam and admin DTOs.
- Payment Infrastructure owns EF mapping, migration, store and DI.
- Payment Endpoints own the admin/storefront routes and use `ISender`, `ApiResponseFactory` and the existing admin authorizer.
- No Host business route, no cross-module DbContext, no provider adapter registration on create.

## Behaviour

- Code is required, trimmed/lowercased at domain creation and immutable afterwards.
- Name is required fallback; translation rows are optional per language.
- AccountingCode is optional and blank becomes null.
- MethodType is closed to `Gateway`, `Manual`, `Wallet`.
- Built-in system codes `gateway`, `manual`, `wallet` cannot be physically deleted.
- Dependency-free non-system rows can be deleted; payment/attempt/hold-override dependencies reject deletion.
- Storefront offers only active rows whose stable code is executable and available; a new reference row does not register execution.
- Historical payment provider codes remain snapshots and are not rewritten.

## Scenarios

- Create → GET independent reread → update → GET reread → delete (dependency-free).
- Duplicate code → typed `payment.method.code_duplicate`.
- System delete → typed `payment.method.system_protected`.
- Missing method → typed `payment.method.not_found`.
- Inactive method excluded from storefront but present in admin list/history.
- AccountingCode blank accepted and null.
- Translation duplicate/malformed rejected.
- Concurrent update → typed concurrency conflict.
- Unauthorized admin → 401/403 before handler.
- Both editions: Payment migration current, seeded identities, storefront 200.

## Migration

Forward-only `20261202090000_AddPaymentMethodReference`; creates both tables/indexes and seeds stable gateway/manual/wallet rows with a raw SQL insert. Canonical `switch-edition.ps1 -Action Prepare` applied it to `tooba_alpha` and `tooba_marketplace` with verified backups.
