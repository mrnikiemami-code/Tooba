# Physical tree before

Base: `0ad7c1c5351b9f5389f4a74b22cdaf5523ab9ec4`

All capability files involved in this increment already existed at the base:
- `Tooba.Order.Domain/Checkout/AcceptedPromotionIntent.cs` (98 lines at base)
- `Tooba.Order.Application/Checkout/Process/IAcceptedPromotionIntentStore.cs`
- `Tooba.Order.Infrastructure/Checkout/Persistence/AcceptedPromotionIntentStore.cs`
- `Persistence/Migrations/20261229100000_AddAcceptedPromotionIntents.cs`
- `Persistence/Migrations/20261229103000_ProtectAcceptedPromotionIntentDeletes.cs`

The increment modifies the existing Domain aggregate, migrations, DbContext mapping/model snapshot and architecture guards. It does not create a new module capability, project, Host path, or solution-folder move.
