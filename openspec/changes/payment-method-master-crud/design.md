# Payment method reference design

## Context

Payment currently exposes provider codes `gateway`, `manual` and `wallet` from gateway configuration. Those codes are executable adapter identities and must not be replaced by a generic admin row. The reference row is business reference/display/governance data; execution is determined independently by the canonical supported provider code and adapter capability.

## Decisions

- Payment owns the reference rows and translation child rows.
- `Code` is the immutable stable system identity. Built-in `gateway`, `manual` and `wallet` identities cannot be physically deleted; they may be deactivated.
- The owner removed the redundant user-editable execution classification. No `MethodType` is required or persisted in the reference; creating a row does not register an adapter.
- Storefront only offers active rows whose stable code is already recognized and whose execution capability is available in catalogue configuration.
- History keeps provider code snapshots; inactive rows do not prevent historical resolution.
- Physical delete is allowed only for dependency-free, non-system rows.

## Risks

- A row is not an execution capability. Admin copy and API responses must say so.
- Localized names are optional display data; the fallback name is used when a requested language has no row.

## Closure correction — concurrency and permissions

- Store immutable payment-method UUID references in Payment-owned payments, attempts and provider-specific hold overrides, without replacing execution-provider snapshots. Restrictive foreign keys and indexes enforce the committed-state invariant; PostgreSQL insert triggers assign and validate the reference for existing writers, with attempts inheriting the parent reference. Unknown historical mapping or conflicting attempt identity aborts migration; no history rewrite. Current source-supported online providers fake, fake-fail, webhook and fail-closed resolve to the built-in gateway method, while manual/wallet and exact custom references retain their stable codes. Verify actual provider inventory in both DEV databases before applying; do not invent mappings.
- Read-only affordance uses the Payment-owned authorization-only GET manage-capability probe (204 only on the same authorization decision as POST/PUT/DELETE). It is never a substitute for server write authorization, adds no grant and does not dispatch a write. Authorization semantics are unchanged; method reference payloads no longer include the retired execution classification.

## Business reference versus settlement execution — owner correction

- Cash, cheque and cash+cheque are valid business reference examples. They can be defined through the ordinary reference CRUD without an execution classification; they are not automatically executable storefront tenders. No new default rows, accounting behavior, cheque lifecycle, credit policy or mixed-tender execution is introduced by this change.
- Preserve all stable UUIDs, codes, names, translations, activation flags, accounting codes, timestamps, provider snapshots, dependencies, restrictive FKs and triggers. Historical migrations are immutable. The forward migration guards against changing existing built-in selection semantics and drops only the redundant column. Back up and verify both DEV databases before applying; a rollback requires the matching backup and application build, not fabricated legacy metadata.
