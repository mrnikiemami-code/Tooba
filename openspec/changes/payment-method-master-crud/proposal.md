# Central payment-method reference

## Why

Payment method choices are currently derived from gateway configuration and hardcoded catalog labels. There is no single reference row that admins can list, localize, deactivate, or govern, and provider configuration is easily confused with a selectable payment method.

## What Changes

- Add `payment.payment_methods` and localized name rows under the Payment bounded context.
- Seed the stable gateway, manual and wallet identities without changing provider adapters.
- Add admin CRUD with dependency-aware deletion, optional accounting code, activation and sort order.
- Read storefront payment-method choices from the active reference rows while preserving the existing executable provider codes.
- Keep inactive methods resolvable for history but unavailable for new selections.

## Impact

Payment module schema, Admin settings navigation, storefront payment-method projection, and payment method reference governance.
