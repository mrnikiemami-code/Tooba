# Path and namespace

State: `EXACT` by source inspection; runtime path/namespace guard is not run.

- Domain path namespace: `Tooba.Order.Domain.Checkout`.
- Application port path namespace: `Tooba.Order.Application.Checkout.Process`.
- Infrastructure store path namespace: `Tooba.Order.Infrastructure.Checkout.Persistence`.
- Migrations and model snapshot remain in the existing `Tooba.Order.Infrastructure.Persistence.Migrations` namespace, consistent with current migration exemptions.
- No namespace alias workaround was added.
