# TB-296 final candidate 932d512de — BUILD BLOCKED (no product edits by worker)

DEV identity verified: DB `tooba_alpha`, Host 5088, Postgres `postgres-db`.
Pre-migration backup: `/tmp/tb296final2/pre.dump`, SHA256 `7b734f0594f8cc684a0912f99b7dfb6e04a92cb1a9609c492bdcf81c71494242`.
Applied Offer migrations remain through `20261129140000_ActivateNewOfferDeletionCoverage`; pending `20261129150000` / `20261129160000` were NOT applied because the candidate backend does not compile.

## Backend rebuild failure (exact)
`dotnet build src/backend/Host/Tooba.Host/Tooba.Host.csproj -t:Rebuild` → **187 errors**, primary in
`src/backend/Modules/Offer/Tooba.Offer.Infrastructure/Persistence/Migrations/20261129160000_ActivateGuardedReferenceAdmission.cs`:
- line 72,41 / 72,63: `CS1012 Too many characters in character literal`
- line 75,13: `CS0116 A namespace cannot directly contain members such as fields, methods or statements`
- line 75,16: `CS1022 Type or namespace definition, or end-of-file expected`
- line 76,13: `CS9009 String must start with quote character: "`
- line 77,18: `CS8997 Unterminated raw string literal`
- line 81,1: `CS1022 Type or namespace definition, or end-of-file expected`

File inspection shows the raw SQL/class is split: the class closes near line 42 with `""");` and the remaining `DO $gate$` body is appended after the class (lines 44+). This is a candidate source corruption, not a mechanical local edit authorized by this build/test-only task.

## Frontend build failure (exact)
`npm run typecheck`:
- `src/frontend/features/order-carrier-execution/install-jsdom-globals.ts(6,23): TS7016 Could not find a declaration file for module 'jsdom'`
- `...(63,14): TS2339 Property 'setAttribute' does not exist on type 'HTMLDialogElementPolyfill'`
- `...(66,14): TS2339 Property 'removeAttribute' does not exist on type 'HTMLDialogElementPolyfill'`

`npm run build` → `Next.js build worker exited with code: 1 and signal: null`; `.next/BUILD_ID` no longer exists. No product-code fix applied.

## What was still safely executed
- `reference-schema-preflight.sql` (read-only, `ON_ERROR_STOP`) PASS on the existing DB:
  expected Offer reference columns all present; no unclassified `*offer_id*`; coverage epochs only `0` (3327) and `1` (2); no epoch > 2.
  Log: `reference-schema-preflight.log`.
- Host 5088 restored with the previously built binary `.tmp-shipping-host/Tooba.Host.dll`
  SHA256 `BC8466194D2F6EEA22FCD90B08886316E824505B824C6E39F10A290EB75E34DD`; `/health` 200.
- Next 3000 is not running because the candidate frontend build failed and removed `.next`.
- No synthetic fixtures were created; no coverage/owner data mutated.

## D01–D14
**ALL NOT_RUN** — the candidate cannot be built, migrations 150000/160000 are not applied, and no new Host/Next candidate is available; the prepared `verify-final-race.cjs`/`verify-final-ui.cjs` require the new epoch-2 binary and a served frontend.

## Required architect repair
1. Restore/split `20261129160000_ActivateGuardedReferenceAdmission.cs` so the raw SQL and class boundary are valid C#.
2. Resolve the frontend `jsdom` declaration/polyfill typing used by the new mount harness (or exclude the non-product test file from the production Next typecheck through an authorized config/test-boundary repair; no guard weakening).
3. Rebuild the exact candidate and reissue the verification-only task.

No product-code changes were made by this worker.
