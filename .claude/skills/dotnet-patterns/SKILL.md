---
name: dotnet-patterns
description: Idiomatic .NET 8 / C# patterns for Tooba Backend Development - DI registration, async/await, CQRS handlers, EF Core repositories, validation, error results, option binding, and known anti-patterns. Use when writing or reviewing C# in this repository.
origin: ECC
license: MIT
provenance: affaan-m/ECC @ 58749dcbb288910eafe63fe521fe4180beb05596 (SKILL.md only)
adapted_for: Tooba (.NET 8, CQRS + DDD, Postgres, module boundaries)
---

# .NET Patterns (Tooba)

Idiomatic C# and .NET 8 patterns for this repository. Tooba rules always win over generic advice:
no new external database, no Testcontainers in module tests, existing CQRS/error/localization
conventions stay authoritative.

## When to Activate

- Writing or reviewing C# inside `src/backend`
- Adding a command, query, handler, endpoint, or EF mapping
- Refactoring a module and unsure where a concern belongs

## 1. Composition Root, Not Service Locator

Register in the module's `Add<Module>Module` extension; never resolve from `IServiceProvider`
inside domain or application code.

```csharp
public static IServiceCollection AddOfferModule(this IServiceCollection services)
{
    services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(OfferModule).Assembly));
    services.AddScoped<IOfferRepository, OfferRepository>();
    return services;
}
```

## 2. CQRS Golden Path

`Endpoint -> ISender.Send -> Handler -> Ports -> Infrastructure`. Endpoints are thin: translate
HTTP into a command/query, translate the result into a response. No business logic in endpoints.

```csharp
public sealed class CreateOfferHandler(
    IOfferRepository repository,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IRequestHandler<CreateOfferCommand, Result<OfferDto>>
{
    public async Task<Result<OfferDto>> Handle(CreateOfferCommand request, CancellationToken cancellationToken)
    {
        var created = Offer.Create(request.Name, request.Channel, clock.GetUtcNow());
        if (created.IsFailure) return created.Error;

        await repository.AddAsync(created.Value, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OfferDto.From(created.Value);
    }
}
```

## 3. Explicit Results, Not Exceptions for Expected Failure

Throwing is for bugs and infrastructure faults. Expected domain outcomes travel as a typed result
carrying a known error key so the surface can localize it.

```csharp
var result = await sender.Send(command, cancellationToken);
return result.Match(
    ok => TypedResults.Created($"/api/offers/{ok.Id}", ok),
    error => error.ToProblem());
```

## 4. Nullability and Constructor Guarding

Enable nullable reference types. Guard required dependencies once, at construction.

```csharp
public sealed class PricingService
{
    private readonly IPricingRepository _repository;

    public PricingService(IPricingRepository repository)
        => _repository = repository ?? throw new ArgumentNullException(nameof(repository));
}
```

## 5. Async All the Way

Never block on async. One `CancellationToken` threaded from the endpoint to EF Core.

```csharp
public async Task<Offer?> FindAsync(Guid id, CancellationToken cancellationToken) =>
    await _db.Offers.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
```

## 6. EF Core in the Infrastructure Layer Only

- Map entities with `IEntityTypeConfiguration<T>` and register each mapping from the module DbContext.
- Keep the model snapshot, the migration, and the designer in sync; a raw-SQL migration without a
  designer file makes `has-pending-model-changes` lie.
- Immutability that the contract requires belongs in the database as triggers, not only in C#.

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    OfferMapping.Map(modelBuilder);
    OutboxMessageMapping.Map(modelBuilder, Schema);
}
```

## 7. Options Pattern for Configuration

```csharp
public sealed class PricingOptions
{
    public const string SectionName = "Pricing";
    public required string Currency { get; init; }
}

builder.Services.Configure<PricingOptions>(builder.Configuration.GetSection(PricingOptions.SectionName));
```

## 8. Module Boundaries

A module references another module's **Contracts** assembly, never its Domain or Infrastructure.
Cross-module reads go through a contract port resolved from DI.

## Anti-Patterns

| Anti-pattern | Fix |
|---|---|
| `async void` | return `Task` |
| `.Result` / `.Wait()` | `await` |
| `catch (Exception) { }` | handle or rethrow with context |
| `new Service()` inside a handler | constructor injection |
| `dynamic` in business logic | generics or explicit types |
| Mutable `static` state | DI lifetime or `ConcurrentDictionary` |
| Business logic in an endpoint | move to the handler |
| A second database or Testcontainers in module tests | use the existing test infrastructure |

## Testing

Follow `csharp-testing`. Tooba convention is plain xUnit asserts; do not introduce a new assertion
or mocking library just for style.
