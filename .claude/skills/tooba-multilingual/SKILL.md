---
name: tooba-multilingual
description: AQ-01 multilingual authority for Tooba. Use whenever a change touches a visible string, API error, number, date, currency or locale-dependent value. Enforces the central locale registry instead of feature-local strings.
---

# Tooba Multilingual (AQ-01)

There is exactly one language authority in this repository: the central locale registry, provider and message catalogs. Nothing local may compete with it.

## Rules

- Locales are configured dynamically. Never hardcode a locale list into a feature.
- Read the active culture's direction, calendar, number formatting and currency formatting from the central provider.
- Propagate the active locale to API calls so the server returns the same language the user is reading.
- Every customer-facing string is a stable typed key resolved from the resource catalog.
- Error keys are stable identifiers, not sentences. The catalog owns the sentence.
- Raw technical identifiers, fixture names and internal enum names are never customer-facing.
- Fallback is coherent: a missing key falls back through the configured chain, never to a raw key shown to a user.
- Persian labels and errors are right-to-left and fully localizable.

## What a worker must produce

- The exact keys added, and the actual catalogs (FA/EN/RU and any other configured language) that received each one.
- The consumer paths that render each key.
- Confirmation that no literal customer-facing prose was introduced in a component.
- Anything unverified marked `UNVERIFIED`.

## Negative examples (do not do these)

- `const title = "کمپین جدید"` inside a component.
- A feature-local `messages.ts` that shadows the central catalog.
- Formatting a number with `toFixed` and calling it localized.
- Returning an English error key to a Persian user because the API locale was not propagated.
- Creating a second direction detection mechanism.
