# S08-A architect review — reference authoring activation

Date: 2026-12-09. Reviewed evidence tip: `63f0e95f5de6ed33e546782648cbbb1446d1bf36`. Executed source: `a575dd85b1469aeea213783892b20b7c2737e367`.

## Decision

REFERENCE_AUTHORING_ACCEPTED_WITH_EVIDENCE_GAP. Do not declare full S08 or schema-1 execution accepted. The remaining evidence gap may be closed in the next consolidated acceptance run; do not repeat the entire activation handover or previously accepted scale tests solely for this gap.

## Independent repository inspection

- Compare executed source to evidence tip: two forward commits, zero divergence, changes confined to the reference-activation evidence directory.
- Read reference-activation README, private HTTP and guards logs, final browser JSON and retirement JSON. Build 0 errors reported; actual test logs show 4/4 private HTTP and 13/13 guards, no skips within those filters.
- Browser JSON shows actual campaign create 201, save 200 revision 2, small and large picker, all 21 seeded groups present, reopen, three language labels, four RTL widths with zero horizontal overflow, 401/403 and stale 409.
- Retirement JSON shows inactive resolution with all three labels, empty active list and rejected re-save 400. Preserve historical references and do not hard-delete. The re-save behavior is recorded, not a blanket decision about future editing policy.
- Cleanup and build details are reported in the evidence index; no independent local execution or database access by the architect.

## Evidence discrepancy

The README claims mixed inclusion/exclusion PASS. The final browser JSON at `checks.treeSaveResponse.definition.nodes` contains exactly one exclude-side node: root group `78710513-9aa2-4e7a-b044-819ecafc1147` with no children. All 21 customer-group leaves and the membership-level leaf are on the include side. Thus this evidence proves inclusion, not persistence of a nonempty exclusion. The group search narrowing claim is also not independently established by the final browser JSON (the group list requests shown use an empty search; level filtered count is recorded).

Next consolidated runtime gate: use a real nonempty exclude criterion, save and independently reopen, assert its exact leaf ID and side, verify exclusion precedence during actual economic execution, and capture a nonempty group-search request and returned narrowed rows. Do not turn missing evidence alone into speculative production code changes. Preserve prior evidence and use existing DEV infrastructure.

## Explicitly open

- Supplementary bulk closure cases and six Promotion opt-in skips remain NOT_RUN.
- S08-B and schema-1 economic execution remain NOT_RUN; production activation is not authorized by this review.
- Baseline 94 Host architecture failures, three FE failures and ProductVariantMatrix failures are not resolved by this evidence-only run.
- No application source change is made by this review. Future work remains on the existing branch; no local access, new infrastructure or branch.
