# S11 — three frontend guard findings: scope and provenance

Owner clarification (2026-12-25): repair Promotion only; do not refactor unrelated features to clear repository-wide legacy debt.

Reviewed integrated source b2b1da8bbb1cce5d070abee8e06945c962e92539; issued common base c18a5f5ca636e06d2d22501bfc59d01e02d9626a. Using GitHub remote git trees (recursive, not truncated) and exact file content, reconstructed the three guard predicates without running local Node or CI. All 1,598 eligible tracked frontend source files at integrated SHA were read and physically counted per FE-SIZE (newline split). All legacy size-baseline paths exist. Both unchanged guard source blobs, both unchanged baseline blobs, and all 34 unique implicated source paths have identical Git blob SHAs in the issued base and integrated source. The 73 changed paths in base-to-integrated comparison intersect none of the implicated files. Thus **zero newly introduced violations from S11 in these three predicates**. This is verified remote structural evidence, not a successful execution of npm run test:architecture; whole-repository guards still fail on existing out-of-scope debt.

## FE-FOLDER-001 (23 files)

- `src/frontend/app/admin/admin-carrier-shipment-panel.tsx`
- `src/frontend/app/admin/admin-create-shipment-modal.mount.test.ts`
- `src/frontend/app/admin/admin-fulfillment-work-queue-271.mount.test.ts`
- `src/frontend/app/admin/admin-fulfillment-work-queue-columns.tsx`
- `src/frontend/app/admin/admin-order-accepted-group-shipment-252.test.ts`
- `src/frontend/app/admin/admin-order-group-carrier-execution.tsx`
- `src/frontend/app/admin/admin-order-operational-delivery-section.tsx`
- `src/frontend/app/admin/admin-order-operational-delivery.mount.test.ts`
- `src/frontend/app/admin/admin-order-operations-view.mount.test.ts`
- `src/frontend/app/admin/admin-return-workspace-276.mount.test.ts`
- `src/frontend/app/admin/admin-return-workspace-277.mount.test.ts`
- `src/frontend/app/admin/admin-return-workspace-279.mount.test.ts`
- `src/frontend/app/admin/admin-return-workspace-280-r1.mount.test.ts`
- `src/frontend/app/admin/admin-return-workspace-280.mount.test.ts`
- `src/frontend/app/admin/admin-return-workspace.tsx`
- `src/frontend/app/admin/admin-shipment-plan-270r2.mount.test.ts`
- `src/frontend/app/admin/admin-shipment-plan-attempt.ts`
- `src/frontend/app/admin/admin-shipment-plan-modal.tsx`
- `src/frontend/app/admin/operational-group-occurrence-store.ts`
- `src/frontend/app/admin/product-physical-specification-fields.tsx`
- `src/frontend/app/admin/product-physical-specification-roundtrip-fixture.tsx`
- `src/frontend/app/admin/product-physical-specification.mount.test.ts`
- `src/frontend/app/admin/product-physical-specification.ts`

## FE-FOLDER-002 (9 exports in src/frontend/app/admin/admin-api.ts)

- `AdminCourierReturnCase`
- `AdminDamagedResolution`
- `AdminReturnReceiptLine`
- `AdminAcceptedShippingGroup`
- `AdminOperationalDeliveryLine`
- `AdminOperationalDeliveryMember`
- `AdminOperationalFeeBreakdown`
- `AdminOperationalDeliveryGroup`
- `formatAdminShipmentStatus`

## FE-SIZE (15 files; exact line count)

| File | Actual | Allowed |
|---|---:|---:|
| `src/frontend/app/admin/admin-api.ts` | 1399 | 1002 |
| `src/frontend/app/admin/admin-order-items-shipping-panel.tsx` | 1210 | 884 |
| `src/frontend/app/admin/admin-order-operational-delivery-section.tsx` | 1854 | 800 |
| `src/frontend/app/admin/admin-order-operational-delivery.mount.test.ts` | 4276 | 800 |
| `src/frontend/app/admin/admin-return-workspace.tsx` | 2303 | 800 |
| `src/frontend/app/admin/admin-shipment-plan-270r2.mount.test.ts` | 1010 | 800 |
| `src/frontend/app/returns/return-request-modal.tsx` | 890 | 800 |
| `src/frontend/app/storefront/storefront-shipping.tsx` | 1427 | 945 |
| `src/frontend/app/stories/management/StoryManagementScreen.tsx` | 3541 | 800 |
| `src/frontend/design-system/app-data-grid/AppDataGrid.tsx` | 1096 | 1086 |
| `src/frontend/design-system/app-grid-selection/AppGridSelectionDialog.tsx` | 966 | 800 |
| `src/frontend/features/admin-shipping-authoring/ui/authoring-screen.tsx` | 1211 | 800 |
| `src/frontend/features/order-carrier-execution/order-group-carrier-execution.mount.test.ts` | 961 | 800 |
| `src/frontend/features/order-carrier-execution/order-group-carrier-execution.tsx` | 1024 | 800 |
| `src/frontend/features/order-operational-groups/ui/post-dispatch-exception-dialog.tsx` | 1170 | 800 |

## Decision

No Promotion source correction is indicated by these three findings. No files relocated, no API exports changed, no guard/baseline changes, no unrelated refactor. Actual integrated typecheck, focused tests, all architecture guard outputs (including exact baseline/candidate evidence), Fast Build and DEV acceptance remain pending. AQ-07's repository-wide failure is not reported as PASS. S11 remains unaccepted until the existing delivery/acceptance method is satisfied; tests can proceed without broadening product scope. The worker branch is still at 837b03a6c802a4d72f135e7d25074a92a36d80c3; the integrated source is on the architect branch. No worker or main ref changed by this review.
