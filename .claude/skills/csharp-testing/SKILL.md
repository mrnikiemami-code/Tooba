---
name: csharp-testing
description: xUnit testing for Tooba C# - test naming, Arrange-Act-Assert, theory data, deterministic time, module-level scoping, and proving a change without a full-solution run. Use when writing or reviewing tests in this repository.
origin: ECC
license: MIT
provenance: affaan-m/ECC @ 58749dcbb288910eafe63fe521fe4180beb05596 (SKILL.md only)
adapted_for: Tooba (xUnit, Postgres module tests, architecture guards)
---

# C# Testing (Tooba)

Tooba tests use **xUnit** with plain `Assert`. Do not add FluentAssertions, NSubstitute, Moq or
Testcontainers to a module test project: the module test strategy already exists and must not be
forked.

## When to Activate

- Writing tests for a new command, query, policy, or mapping
- Reviewing whether a change is actually proven
- Deciding how much verification a scoped change really needs

## 1. Test Stack

| Tool | Role in Tooba |
|---|---|
| **xUnit** | the test framework, everywhere |
| **`Assert.*`** | assertions; plain xUnit, no extra assertion library |
| **In-memory test doubles** | hand-written fakes, not a mocking framework, in module tests |
| **`SkippableFact`** | host-level tests that need infrastructure |
| **Architecture guard suite** | AQ-01..08 baseline comparison |

## 2. Naming: Behavior, Not Method Name

Maple-style readability; the name states the rule and the condition.

```csharp
[Fact]
public async Task Expired_campaign_cannot_accept_a_new_benefit()
[Theory]
[InlineData("")]
[InlineData("Unknown")]
public void Unsupported_channel_value_fails_closed(string configured)
```

## 3. Arrange-Act-Assert

Keep one reason to fail per test. Build the system under test in the arrange block.

```csharp
[Fact]
public async Task Creating_an_offer_persists_it_once()
{
    // Arrange
    var repository = new FakeOfferRepository();
    var handler = new CreateOfferHandler(repository, new FakeUnitOfWork(), TimeProvider.System);

    // Act
    var result = await handler.Handle(new CreateOfferCommand("Spring", "Marketplace"), CancellationToken.None);

    // Assert
    Assert.True(result.IsSuccess);
    Assert.Single(repository.Added);
}
```

## 4. Deterministic Time and Identity

Never read the wall clock or `Guid.NewGuid()` inside a handler. Inject `TimeProvider` and an id
source so the test can pin them.

## 5. Theory Data for Closed Value Sets

When a policy must reject everything outside a known set, enumerate the invalid values.

```csharp
[Theory]
[InlineData("")]
[InlineData("1")]
[InlineData("99")]
[InlineData("Direct,Marketplace")]
[InlineData("NotAChannel")]
public void Undefined_numeric_composite_or_unknown_values_fail_closed(string configured)
{
    Assert.Empty(OfferChannelPolicy.Allowed(configured));
    Assert.Null(OfferChannelPolicy.Default(configured));
}
```

## 6. Async Tests

Return `Task`; never `.Result`. Always pass a real `CancellationToken` (usually
`CancellationToken.None` in a test) so the production signature is exercised.

## 7. Scope: Prove the Change, Not the World

- Run the **specific test project** touched, not the whole solution.
- For an orchestration-only change, do not run the solution build or the architecture suite unless
  an applicable mandatory check requires it.
- For architecture gates, compare **failure IDs**, not pass/fail totals; a shifting total hides a
  newly broken rule behind a fixed one.

## 8. What a Test Must Not Do

| Forbidden | Why |
|---|---|
| A new in-memory or external database | Tooba already has one strategy; a second one drifts |
| Testcontainers in a module test | host-level concern only |
| Network or paid provider calls | slow, flaky, expensive |
| Asserting a localization string literal | assert the error **key**, not the text |
| A passing test that only proves a mock was called | prove the observable outcome |

## 9. Before Claiming "Tested"

State the exact command, the exact project, and the exit code. A skipped or inconclusive test is not
a pass.
