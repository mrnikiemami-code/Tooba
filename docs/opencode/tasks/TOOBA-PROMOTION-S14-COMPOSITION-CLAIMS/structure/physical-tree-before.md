# Physical tree before

Base: `0ad7c1c5351b9f5389f4a74b22cdaf5523ab9ec4`

The Order capability folders already existed. The following S14-08 intent-specific files did not exist at this base:
- `Tooba.Order.Domain/Checkout/AcceptedPromotionIntent.cs`
- `Tooba.Order.Application/Checkout/Process/IAcceptedPromotionIntentStore.cs`
- `Tooba.Order.Infrastructure/Checkout/Persistence/AcceptedPromotionIntentStore.cs`
- The two new Order-owned persistence migrations and their model-snapshot entry.
- Focused Checkout and Architecture guard tests.

No project, top-level folder, Host path, or solution-folder move was required.
