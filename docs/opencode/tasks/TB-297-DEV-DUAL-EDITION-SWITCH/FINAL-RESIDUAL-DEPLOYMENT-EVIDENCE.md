# TB-297 final residual verification & deployment (HEAD baa03bc3)

## Inactive-axis DEV test (only requested test)
`CatalogWorkspaceInactiveAxisDevTests.Inactive_bound_axis_is_rejected_and_same_active_axis_is_accepted`
executed once against existing `tooba_alpha` (system `7644592530349551654`) with local non-logged
`TOOBA_TB297_INACTIVE_DEV_CONNECTION` and `TOOBA_TB297_INACTIVE_DEV_VERIFIED=1`; flags cleared afterward.
**PASS 1/1** (`inactive-axis-devtest.log`): uniquely tagged module-owned fixture; inactive bound axis rejected with
`catalog.workspace_variant_create_rejected`; exact same input with only active flag true creates one Draft/no-default;
whole transaction rolled back; independent post-rollback read shows zero product/variant/definition/option/binding/category rows.
No Testcontainers, migration, schema creation, shared mutation or committed write.

## Integrated backend deployment (permanent)
Integrated HEAD backend built once: Host DLL `E420F309C8FEF237D6D23DD104EC7840CEBD9E73D203EDC917895B9667DAE757`.
Canonical launcher deployed it under the managed stop-lease; prepared manifest hostSha updated coherently to `E420F309…`;
recovery binary `host.recovery-38E5` and `prepared.json.recovery-38E5` preserved (SHA `38E5CF13C3C19E75792248D95D5EE9599BB3351079562DC5BC664C85A859EC18`).
Both switches verified: Marketplace provenance `dev-marketplace/marketplace`, then SingleStore provenance
`dev-singlestore/store-alpha/tenant-alpha`; final SingleStore PID **21668**, health **200**, one listener, prepared true.
No new DB/Host/branch/worktree, migration, reset, frontend build or full matrix replay.

## AQ evidence completion (source-audited; no formal ACCEPT)
- **AQ01**: registry locale (`src/frontend/lib/i18n/registry-locale-model.ts`; offer workspace `useRegistryLocale`), DB language registry via `ILanguageLookup` and `ShippingOfferMethodLookup.ResolveLanguageIdAsync`; explicit fallback order default code → first nonempty translation → code/service; browser `marketplace-browser.log`/`singlestore-browser.log` FA RTL / EN LTR.
- **AQ02**: Host boundary `DualEditionDevTarget` (Development, edition/deployment/tenant/ref, local DB + system id, transport, sandbox, managed lease), `ToobaModuleComposition`; `ShippingModule` DataProtection; opt-in Marketplace reference/sellable/seller/admin and Shipping one-level seed vs baseline direct DB-context bootstrap; admin/seller authorizers; outbox edition/deployment and MP transport DB.
- **AQ03/AQ05: N/A** — integrated diff is backend/test only; no frontend production or UI component change.
- **AQ04**: `POST /v1/admin/products/{id}/variants` → MediatR `CreateWorkspaceVariantCommand` → `IProductVariantDirectory.CreateWorkspaceVariantAsync` → typed `Result`; no new endpoint/controller; fixture operations use existing commands. The dev-only inactive test calls the pre-existing directory transactionally for rollback proof (not HTTP); HTTP selected-axis/option rejection remains the ec6f294c evidence.
- **AQ06/AQ07/AQ08**: integrated source diff only `ProductVariantDirectory.cs` + `ProductVariantMatrixTests.cs` plus task artifacts; no new dependency, endpoint, locale authority or migration; production LOC 1246→1238; Host focused 38/38 and runner 7/7 preserved; frontend architecture 26/23/9 remains pre-existing unrelated; no new frontend path; Host boundary above.
- **Receipt inputs**: `RECOVERY-SCOPE-RECONCILIATION.json` (12 IDs ordered/matched, historical 12 PASS), `S01-S12-EVIDENCE-INDEX.md` (blob IDs), `gate-self-test.log` PASS (positive +14 negative), `FINAL-LEDGER.json` 12/12. Original machine-readable `ACCEPTANCE-MATRIX.json` is absent; **formal receipt remains BLOCKED**; no matrix synthesized, no gate altered, no ACCEPT claimed. OpenSpec remains N/A under governance, not a PASS.

No new branches/worktrees/databases/Testcontainers/migrations/frontend build/repeated regression; all 12 previous PASS and both DBs preserved.
