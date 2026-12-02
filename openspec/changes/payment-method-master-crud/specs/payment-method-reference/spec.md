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
