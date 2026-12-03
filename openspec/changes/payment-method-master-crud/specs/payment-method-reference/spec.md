# Payment method reference

## ADDED Requirements

### Requirement: Central payment-method reference
Payment SHALL own a centralized, localized reference of selectable payment methods with a stable immutable code.

#### Scenario: list active methods
- **WHEN** an authorized caller reads the storefront payment-method projection
- **THEN** it SHALL return only active methods whose stable code has an existing supported execution adapter.

#### Scenario: inactive method
- **WHEN** an administrator deactivates a method
- **THEN** it SHALL remain available for historical provider-code resolution but SHALL NOT be offered for a new selection.

#### Scenario: accounting code optional
- **WHEN** an administrator creates or updates a method without an accounting code
- **THEN** the method SHALL be accepted and the accounting code SHALL remain null.

#### Scenario: dependency-aware delete
- **WHEN** an administrator deletes a method with payment-history dependencies or a built-in system identity
- **THEN** the operation SHALL be rejected and the method SHALL be deactivated instead.

#### Scenario: create does not enable execution
- **WHEN** an administrator creates a new reference row with no supported executable adapter
- **THEN** no new payment execution path SHALL become available.

#### Scenario: concurrent dependency and deletion
- **WHEN** a dependency insert and a method delete race in the Payment database
- **THEN** a committed dependency SHALL prevent deletion, and a committed deletion SHALL prevent the dependency from being inserted; no committed orphan is permitted.
- **AND** rejected deletion due to a dependency SHALL return the existing dependency-conflict error.

#### Scenario: authenticated view-only administrator
- **WHEN** an administrator is authorized to read but lacks payment-method management permission
- **THEN** list and detail SHALL remain readable, the manage-capability probe and every mutation SHALL be denied, and the UI SHALL expose no mutation controls.
- **AND** if the authorization service is unavailable the UI SHALL fail closed; server-side mutation authorization remains authoritative.

- **AND** the view-only actor SHALL NOT be able to obtain management permission indirectly through AccessControl role/assignment mutations or self-enrollment via its HTTP bootstrap.

#### Scenario: Development authorization projection after restart
- **WHEN** either existing managed Development edition restarts using the InMemory authorization adapter with a durable, correctly scoped view-only platform assignment
- **THEN** the authorization projection SHALL restore membership without inventing additional permissions or durable assignments.
- **AND** Marketplace SHALL use its existing platform authorization scope and Tenant-NULL durable roles, without creating a business tenant.
- **AND** production or non-InMemory modes SHALL NOT execute this Development replay.

### Requirement: Business reference independent of execution classification
The payment-method reference SHALL accept valid business codes and localized names without an execution-family field in its UI, API or persistence model. Provider selection SHALL continue to require an active reference with a recognized stable code and existing execution capability.

#### Scenario: cash, cheque or combined cash and cheque reference
- **WHEN** an authorized administrator creates a valid reference such as `cash`, `cheque` or `cash-cheque` without any execution-family value
- **THEN** the reference SHALL be persisted and readable through the ordinary admin CRUD
- **AND** it SHALL NOT become a selectable storefront payment or grant a new execution path merely because it exists or is active.

#### Scenario: preserve existing execution and history
- **WHEN** the redundant execution classification is removed from a database with the canonical built-in code/type pairs
- **THEN** all existing method IDs, names, translations, activation, accounting, timestamps, payment history, provider snapshots and integrity references SHALL remain unchanged
- **AND** a mismatched built-in code/type SHALL abort the migration without silently enabling a formerly rejected selector.
