---
name: tooba-cqrs-ddd
description: AQ-02, AQ-04 and AQ-08 enforcement for Tooba backend work. Use when adding or changing any request, handler, command, query, endpoint or domain rule. Follows the golden Offer pattern exactly.
---

# Tooba CQRS and DDD (AQ-02, AQ-04, AQ-08)

The golden path is the existing Offer module. Follow it; do not invent a variant.

## The only accepted call chain

```
Endpoints  ->  ISender  ->  MediatR Command/Query handler  ->  owning domain / ports  ->  owning Infrastructure
```

Outbound results use `Result`, `SemanticError` and `ApiResponseFactory`. No exceptions as control flow across a module boundary.

## Hard rules

- An endpoint never touches a `DbContext`, a directory implementation or a repository directly.
- A read path contains no writes. A write path does not silently perform reads that belong to a query handler.
- Domain invariants live in Domain. Orchestration lives in Application. Persistence lives in Infrastructure. Endpoints stay thin.
- Validation is explicit and reusable; validators are classified, not sprinkled.
- The handler is actually dispatched through DI and MediatR. A handler that exists but is never wired is not delivered work.
- Foreign modules are reached through their Contracts only. Never a foreign Domain, Application, Infrastructure or DbContext.
- The Host owns composition only. No business behaviour in the Host.
- Domain entities never cross a module boundary; Contracts DTOs do.

## Evidence a worker must return

- The real chain traced end to end, naming each participating type.
- The DI registration that makes the handler reachable.
- The validator and the typed error keys it raises.
- The focused check executed, with exit code.
- Anything unverified marked `UNVERIFIED`.

## Negative examples (do not do these)

- A `Command` class with no consumer, presented as a finished feature.
- An endpoint injecting `PromotionDbContext` because it saved a query handler.
- A query handler that writes an audit row as a side effect.
- Returning a Domain aggregate straight out of an endpoint.
- Registering a handler in a service that is never called.
