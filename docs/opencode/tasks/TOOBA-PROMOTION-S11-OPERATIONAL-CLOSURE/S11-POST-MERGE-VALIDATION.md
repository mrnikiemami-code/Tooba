# Claude — S11 post-merge validation and focused repairs

Branch `opencode/iso-agents-002`. First source candidate `e0e2752abd4b70756509b77d08604f5a66904fbc`. This handoff adds documentation only. Parents in order are worker `0609bcd2d246ae28c48062d771ed3b93accf33dc` and architect `4ce0ffb04443a003389869995ceb9f4e4d67a651`. Route `/fa/admin/promotions/campaigns`.

## Objective

Validate the merged Promotion workspace on the existing authorized DEV environment. Fix reproducible integration defects within Promotion and rerun only affected checks. Follow active AGENTS.md, including fenced writes, Graphify and applicable AQ gates. Preserve unrelated local work. Check HEAD, ancestry and incoming changes before fast-forwarding. Do not merge again, force-push, touch main, start S12, change guards/baselines, or enable publication or economic gates. Existing Catalog/Offer/Pricing changes are already in the parents. Verify dependencies read-only and report any required out-of-scope change separately.

## Run in order

1. **Compile first.** Typecheck frontend with the AGENTS noEmit command. Build the Promotion test project through the existing lane. Check interface implementations, DI and nullable contracts. Inspect both parent diffs for the four manually reconciled files `CampaignContractStore.cs`, `CampaignGiftValuationTests.cs`, `campaign-contract-api.ts`, `preview-contract-mapper.ts`. Confirm exact revision read, monetary strings, immutable shares, step validation and benefit funding overrides agree. Verify the changed rejection code against the actual quantity-policy path. Keep negative assertions meaningful.
2. **Schema before writes.** Compare DEV migration history, models and snapshots. Verify one complete mapping per entity, currency scale, six-place quantities, typed Offer/bundle targets, consent immutability and existing historical rows. Check the Promotion migrations through 20261226012000 and Pricing dependency 20261226010000. Use only approved forward DEV Promotion migrations via the existing procedure. If a prerequisite is missing outside scope, mark affected cases blocked and continue independent checks. No reset, duplicate migration, editing applied history or applying unrelated changes.
3. **One focused pass.** Run the affected Promotion contract, gift valuation, participation, typed quantity/price, scoped mixed matrix, condition semantics and stored matcher tests. Run FE mapper/reverse, gift commitment API, seller participation, tier gift, scoped price, paid bundle and monitor mount tests. Include changed test files absent from old receipts. Verify actual DEV save → independent GET/DB → confirm → successor for the following cases, combining compatible cases.
   - Product quantities 1/40, reject 41, duplicates and stale scope atomically. Nested price AND/OR/NOT initial and stored results agree. No widening on missing facts.
   - Offer and mixed bundle prices 1/60, reject 61 or stale revision. Check the mixed target path against authoritative price, ownership, membership and applicable stock rules. Ensure no bypass through legacy bundle-only checks. Verify six-place values, invalid step, whole bundle units, independent money/quantity caps and zero versus absent.
   - F04/F05 integration. Retain selected reference, supplier, correct funding, tier/choice stock semantics and exact frozen amounts/shares after a price change. Seller letter presents complete terms. Verify one authorized response/exclusion with independent reread, reject stale, expired, incomplete and foreign cases. Successor leaves earlier commitments and consent immutable. Verify actor switch and no operational fixture fallback.
   - F07 affected path only. Reuse valid earlier measurements. Rerun the named 500k authored-letter provider case once if the changed frozen read path affects it. Keep 500k dynamic eligibility separate and explicitly blocked without an authorized fixture. No blanket 123-check replay or repeated browser suite.
4. **Finish once.** Run applicable AQ-01–08 checks, existing frontend architecture and backend guards, report actual delta against 23/9/15 legacy entries. After fixes and source freeze run one integrated Fast Build under the existing lane. No full-solution build. Clean only provably test-owned disposable data via supported procedures.

## Return

Update the existing S11-FINAL-INTEGRATED-VALIDATION.md with a dated post-merge section, retaining prior evidence. Include exact tested SHA, commands, exit/counts, elapsed time, sanitized DB/HTTP results, migration state, remaining blockers and cleanup. Distinguish PASS, FAIL, SKIP, NOT_RUN and BLOCKED. Commit owned fixes separately from evidence, push fast-forward, verify remote parity and return both SHAs. No final S11 acceptance by inference.

STOP_FOR_ARCHITECT
