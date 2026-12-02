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
