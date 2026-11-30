# TB-CATALOG-VARIANT-SCHEMA-GUARD runtime verification (candidate 9db9f4841)

Candidate `9db9f4841d2a6703c1b806236a395476024d8c3c`; build backend only.
First publish attempt failed with transient `MSB4166` (child node exited; NuGet audit source unreachable warnings). Single `-m:1 -p:NuGetAudit=false` rebuild of the same candidate succeeded; Host DLL `45C3941187CF7E2E814813ACFDDFF32D0EAC0005906B00527C471355733910A8`.
Focused regression `ProductVariantMatrixTests.Empty_axes_message_and_no_fake_singleton`: **Passed 1/1** (`focused-test.log`).

## Authorized DEV runtime proof (candidate Host, existing tooba_marketplace)
Prepared original Host bytes/manifest backed up (`host.original`, `prepared.json.original`); temp prepared identity set to candidate SHA coherently; candidate Host started on the same managed :5088 Marketplace, provenance `Marketplace/dev-marketplace/marketplace`; no second listener.
- Globally enabled but category-unbound axis: POST `/v1/admin/products/01a22980-ab38-7000-9915-91e347f22615/variants` (seed product, old category without color effective axis) → **400 `workspace.variant.create.rejected`**; PG seed variants stayed **1**.
- Duplicate: POST `/v1/admin/products/01a229ea-308d-7000-90a7-53c7481a8167/variants` (bound category, existing color=black) → **400 `workspace.variant.create.rejected`**; PG product variants stayed **1**.
- Valid effective axis: run-owned product `01a22ab1-c0d5-7000-b51b-fcb40edc90b0` created under the TB297 category (`01a22a8a-…`, color variant axis); POST variant color/black → **Draft** `01a22ab1-c4e6-7000-964c-29aa495919c8`, code `TB297-GUARD-VALID`; independent workspace readback Draft and independent PG row confirmed. Canonical cleanup `DELETE /v1/admin/products/{id}` → **204**, PG residual product/variant **0/0**.
- No side effects: TB297 product `01a229ea…` remains Published, variant `01a229eb…` Published/default, readiness true/NoDefaultVariant false; seed product Published with 1 variant; seed offers 2; no guard fixture rows remain.

Restore: candidate Host stopped; original prepared Host bytes (`38E5CF13…`) and manifest restored; SingleStore started PID 31804, health **200**, prepared true. No source merge into TB297, no migration/reset/frontend build/broad rerun. Evidence: this file + `focused-test.log`.
