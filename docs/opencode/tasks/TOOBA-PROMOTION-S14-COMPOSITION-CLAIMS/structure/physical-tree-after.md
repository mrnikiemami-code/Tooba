# Physical tree after

Candidate: `18d47b3d5962399caab86c8148b99dda8ab13f1f`

New source paths:
- `src/backend/Modules/Order/Tooba.Order.Domain/Checkout/AcceptedPromotionIntent.cs`
- `src/backend/Modules/Order/Tooba.Order.Application/Checkout/Process/IAcceptedPromotionIntentStore.cs`
- `src/backend/Modules/Order/Tooba.Order.Infrastructure/Checkout/Persistence/AcceptedPromotionIntentStore.cs`
- `src/backend/Modules/Order/Tooba.Order.Infrastructure/Persistence/Migrations/20261229100000_AddAcceptedPromotionIntents.cs`
- `src/backend/Modules/Order/Tooba.Order.Infrastructure/Persistence/Migrations/20261229103000_ProtectAcceptedPromotionIntentDeletes.cs`
- `src/backend/Modules/Order/Tooba.Order.Tests/Checkout/AcceptedPromotionIntentTests.cs`
- `src/backend/Modules/Order/Tooba.Order.Tests/Checkout/AcceptedPromotionIntentStoreTests.cs`

Existing `OrderDbContext.cs`, `OrderModule.cs`, `OrderDbContextModelSnapshot.cs`, and the two existing architecture guard files were extended in place. No new project or solution entry was introduced.
