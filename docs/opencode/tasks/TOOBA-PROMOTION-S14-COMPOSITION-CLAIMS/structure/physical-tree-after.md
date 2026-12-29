# Physical tree after

Candidate: `0f33d4f84b0279d4b7b9ab77fda75b3da572d33e`

Existing authoritative capability paths remain:
- `src/backend/Modules/Order/Tooba.Order.Domain/Checkout/AcceptedPromotionIntent.cs`
- `src/backend/Modules/Order/Tooba.Order.Application/Checkout/Process/IAcceptedPromotionIntentStore.cs`
- `src/backend/Modules/Order/Tooba.Order.Infrastructure/Checkout/Persistence/AcceptedPromotionIntentStore.cs`
- `src/backend/Modules/Order/Tooba.Order.Infrastructure/Persistence/Migrations/20261229100000_AddAcceptedPromotionIntents.cs`
- `src/backend/Modules/Order/Tooba.Order.Infrastructure/Persistence/Migrations/20261229103000_ProtectAcceptedPromotionIntentDeletes.cs`

Existing `OrderDbContext.cs`, `OrderModule.cs`, `OrderDbContextModelSnapshot.cs`, and the two existing architecture guard files were extended in place. No new project or solution entry was introduced.
