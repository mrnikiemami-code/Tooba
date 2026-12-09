# S08-A architect disposition — consolidated evidence review

Date: 2026-12-09. Reviewed evidence head: `ac701a1351305036612c6a190274e612930d2a78` (remote branch comparison identical before review). Source candidate: `e2cbd702a30e2df524ad242b87e23e1008f401e1`.

Decision: **BLOCKED_ACCEPTANCE — accepted sub-gates retained; not the final activation or machine-gate receipt.** S08-B is not authorized. Review performed solely via GitHub, no local access.

## Accepted evidence and corrections to reporting

- The raw final-closure/alpha-500k and marketplace-500k TRX files each contain one executed, passed lifecycle, including measured 5,000-key teardown batches (100 each for 500,000 periods and states). The additional backend/alpha-500k and backend/marketplace-500k TRX recordings also each pass, with distinct execution IDs and timings. Do not combine metrics across recordings or count duplicate executions as additional functional coverage.
- The independent zero-residual file records all six owned tables and prepared transactions zero in both authorized DEV databases. The lifecycle is accepted on the committed evidence, not asserted to have been re-executed by the architect. Real CustomerAudience PostgreSQL plus synthetic Order stream; separate Order provider checks do not establish real Order 500K cardinality.
- Raw frontend logs contain 40/40 model/API tests + 6/6 condition-builder + 14/14 mount tests (60 executed, all pass) for customer-targeting, and 8/8 API + 5/5 mount (13 executed, all pass) for customer-selection-s07. The worker summary quoted only the final subprocess in each command; do not sum overlapping tests across commands as unique coverage. Retain the raw logs.
- Retain the passing Promotion guards, build, typecheck, existing real campaign create/idempotency/save/reopen, direct selection, tested authorization and RTL evidence according to the reconciled matrix. Do not rerun successful scale or unrelated suites without an affected dependency.
- 94 Host architecture failures, 3 FE architecture failures and the ProductVariantMatrix failure remain failures at the recorded baseline, not waived or proof of pre-S08 absence. AQ-03/06/07 are not globally PASS. Registry activation for fa/en/ru is distinct from missing translated admin strings. Schema-1 economic execution remains prohibited.

## Actual blocking dependency

Program.cs:520 explicitly leaves CustomerAudience routes unmapped. CustomerAudienceEndpointModule.MapCustomerAudienceEndpoints() already exists; AudienceEndpoints maps platform/admin-seller/seller reference and assignment/bulk groups and AudienceAccess enforces distinct permission sets and owner/tenant/market authority. Therefore a 404 is an activation gate, not a missing frontend picker implementation. Both databases have zero audience masters after fixture cleanup. The existing design document docs/architecture/S08-CUSTOMER-AUDIENCE-ACTIVATION.md and docs/architecture/S08-TWO-PACKAGE-CLOSURE.md require schema/authority verification and explicit operator approval before actual activation. Prior private Promotion HTTP authority evidence is not a substitute for CustomerAudience owner HTTP authority. Do not remove the lock, change permission ceilings, seed convenience grants, or enable economic execution to obtain a passing screenshot.

## Narrow remaining acceptance scope (no new package)

1. Reconcile unchanged prior provider evidence by exact source/test/dependency comparison; run only still-unproven mandatory CustomerAudience supplement and Promotion opt-in cases. Explicitly include owner member-read/denial and real tree persistence cases not covered by a prior passing equivalent. Keep skips explicit.
2. Verify both existing DEV schema identities/status, canonical CustomerAudience permissions and ceilings, and real owner HTTP authority in a non-public test harness (platform/admin-seller/seller; wrong owner/market/tenant, missing/revoked grants, unavailable authority). Preserve default unmapped production route inventory until the documented activation requirements and explicit operator approval are met. No new DB/port/worktree or startup migration.
3. After those gates and explicit authorization, use the existing module-owned mapping seam and existing authorized actors; create bounded disposable actual owner reference fixtures through the real API, not direct SQL or fake registry. Verify list/resolve/localized labels, save and independent reopen, retire/negative admission, <=20 AppMultiSelect and >20 AppGridSelectionDialog with actual paging/filter/select-all, exact scope and denial; clean only exact fixture identities. Preserve evidence and distinguish owner reference counts from customer selection counts.
4. Reconcile the immutable original acceptance matrix, pending browser cases and AQ without overwriting evidence, and stop for architect review. No unrelated architecture debt remediation and no full rerun of the accepted 500K lifecycle unless affected.

This is a review record only. No product code, migration, grant, service configuration, test assertion or previous evidence was changed. Actual activation remains pending.
