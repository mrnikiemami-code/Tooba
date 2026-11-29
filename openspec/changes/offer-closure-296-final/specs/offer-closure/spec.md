## ADDED Requirements

### Requirement: Verified Offer lifecycle
Initial and edit activation SHALL follow verified intended owner writes and current revision checks.

#### Scenario: prior owner write fails
- **WHEN** a price, stock, allocation or fulfillment write fails before activation
- **THEN** activation SHALL NOT be performed or reported as successful.

### Requirement: Authoritative creation references
Offer creation SHALL use the existing return-policy authority and stage offered allocation only under existing capability.

#### Scenario: unavailable policy or forbidden allocation
- **WHEN** the return-policy reference fails or the actor lacks allocation capability
- **THEN** the requested invalid intent SHALL NOT be written or silently defaulted.

### Requirement: Exact bounded shipping references
Shipping option reads SHALL use exact published owner/type identities, bounded pages, registry labels and a distinct selected-ID readback.

#### Scenario: selected identity outside current search page
- **WHEN** an authorized actor searches a different page
- **THEN** existing selected identities SHALL remain independently resolved without cross-owner disclosure.

### Requirement: Independent eligible shipping groups
Explicit shipping groups SHALL retain distinct seller/method memberships and validate every member at selection and checkout.

#### Scenario: one seller chooses distinct methods
- **WHEN** two lines of one seller select distinct eligible methods
- **THEN** each group SHALL keep its own eligible membership and historical paid captures SHALL remain unchanged.

#### Scenario: existing selection replacement fails after its first flush
- **WHEN** a previously saved legacy shipping selection is replaced and a failure occurs after deleting old groups but before the new groups are committed
- **THEN** the original draft, groups, line membership and revision SHALL remain durable and unchanged, and no pending failed write SHALL be flushed by a subsequent save.

#### Scenario: competing selection replacement
- **WHEN** a competing replacement advances the persisted selection revision after the previous selection is read
- **THEN** the stale replacement SHALL be rejected without changing the newer selection or downgrading captured evidence.
