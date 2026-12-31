# Capability map

| Responsibility | Owner | Path |
|---|---|---|
| Accepted buyer intent and legal lifecycle | Order Domain / Checkout | `Domain/Checkout/AcceptedPromotionIntent.cs` |
| Intent persistence port | Order Application / Checkout Process | `Application/Checkout/Process/IAcceptedPromotionIntentStore.cs` |
| EF persistence/recovery | Order Infrastructure / Checkout Persistence | `Infrastructure/Checkout/Persistence/AcceptedPromotionIntentStore.cs` |
| Schema and model | Order Infrastructure / Persistence | `Persistence/Migrations/*AcceptedPromotionIntent*.cs`, `OrderDbContext.cs`, snapshot |
| Verification | Order Tests | `Tests/Checkout/*AcceptedPromotionIntent*Tests.cs`, Architecture guards |

Promotion's economic authorization and reserve execution are deliberately not moved into Order; the next cross-module step must use the existing Contracts-only boundary.
