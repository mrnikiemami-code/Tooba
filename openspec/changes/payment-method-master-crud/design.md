# Payment method reference design

## Context

Payment currently exposes provider codes `gateway`, `manual` and `wallet` from gateway configuration. Those codes are executable adapter identities and must not be replaced by a generic admin row. The reference row is a selectable/display/governance record that maps to one supported execution family.

## Decisions

- Payment owns the reference rows and translation child rows.
- `Code` is the immutable stable system identity. Built-in `gateway`, `manual` and `wallet` identities cannot be physically deleted; they may be deactivated.
- `MethodType` is closed to `Gateway`, `Manual` and `Wallet`; creating a row does not register a provider adapter.
- Storefront only offers active rows whose stable code is already recognized and whose execution family is available in catalogue configuration.
- History keeps provider code snapshots; inactive rows do not prevent historical resolution.
- Physical delete is allowed only for dependency-free, non-system rows.

## Risks

- A row is not an execution capability. Admin copy and API responses must say so.
- Localized names are optional display data; the fallback name is used when a requested language has no row.

## Closure correction — concurrency and permissions

- Store immutable payment-method UUID references in Payment-owned payments, attempts and provider-specific hold overrides, without replacing execution-provider snapshots. Restrictive foreign keys and indexes enforce the committed-state invariant; PostgreSQL insert triggers assign and validate the reference for existing writers, with attempts inheriting the parent reference. Unknown historical mapping or conflicting attempt identity aborts migration; no history rewrite. Current source-supported online providers fake, fake-fail, webhook and fail-closed resolve to the built-in gateway method, while manual/wallet and exact custom references retain their stable codes. Verify actual provider inventory in both DEV databases before applying; do not invent mappings.
- Read-only affordance uses the Payment-owned authorization-only GET manage-capability probe (204 only on the same authorization decision as POST/PUT/DELETE). It is never a substitute for server write authorization, adds no grant and does not dispatch a write. Existing list/detail and write payloads are unchanged.
