# Tooba — architect integrated source candidate / independent validation
**Status: BLOCKED_LOCAL_BRIDGE_FINAL_VALIDATION.** Not an architecture certificate, not a deployment, and not an owner UAT approval. The architect has prepared the candidate; Claude is not being asked to redo the work.

Immutable base / verified remote at the start of this turn: `eed870bca0a9cd56cae26038416ec55cd9f42d66`, branch `opencode/iso-agents-002`. No repo mutation. Do not apply to a changed HEAD without revalidation. Exact original preview source: 111/111 Git blob hashes matched. All earlier owner-approved source/evidence stays on the branch. This checkpoint supersedes TOOBA-AQ-POST-FUNDING-VALIDATED.patch. Patch SHA-256: `f8021368625e793734096d93bd3ee612ca917269cfd2905fd5c8663845a31f11`. Git diff reports 50 files including two moves; 52 distinct old/new paths. `git apply --check` passed on the exact materialized base. All changed surviving source files <800 physical lines. No Host/backend, shared design-system, provider, port, branch, worktree, DB, migration or Docker changes. No remote push.

## Source corrections
- Funding interface split from 1234 lines into 175-line composition, 478-line plan editor, 115-line gift valuation, 284-line participation, 194-line helpers. Preserves existing named components, markup and finance rules. Split aggregation uses the existing canonical funding model helper.
- Reward model reduced 1049 -> 712 lines, 344-line extracted definitions/creation/context; original 15 public runtime exports unchanged. Evaluation logic and latest gift valuation fields retained.
- Large central financial/benefit message resource split 2327 -> 24 lines + dedicated FA/EN/RU resources (764 keys each, exact values/order and fallback retained).
- 13 deep feature imports moved to public typed interfaces; reverse route DTO import removed from item-scope adapter. Existing GUID fixture guard retained.
- Actual baseline ESM initialization regression reproduced twice: PREVIEW_PARTNERS accessed before initialization; fixed catalog fixture barrel cycle by using defining leaf model imports. No data/formula change.
- Existing G11 localization/authority guard extended to cover extracted funding source and both actual label consumers, not bypassed.
- Legacy preview 670-key FA/EN dictionaries moved to central typed i18n resources; full 670-key RU map created. Exact runtime FA and EN value/key parity with old dictionaries, placeholder parity, and all 19 condition metadata rows verified.
- 128 prior inline Persian/English branches + 61 operator/condition/selector/template entries now use typed central authoring resources (189 keys with Russian equivalents). Original FA/EN pair text retained. Russian translations authored for this candidate; browser/native-language review still pending.
- Root passes active registry culture rather than fa/en reduction; numeric display, condition reference query culture, date/calendar selection and variant-axis query use actual metadata. Retain legacy date presentation for en-US and preserve legacy fixture aliases. Simulator fixture labels use existing registry resolver.
- Shared UI components remain unchanged. Some existing shared resource catalogs support only FA/EN and still have their documented fallback for RU; some fixture catalog names use existing default-language fallback. Cannot claim full visual RU parity. No fabricated source-language labels or runtime IDs. No full TypeScript compiler validation available here.

## Executed evidence
- Native Node route tests: 218 existing model tests (prior checkpoint and integrated run include these).
- Combined route .test.ts + existing customer-audience, economic, promotion-reference message tests + 3 new architecture resource tests: **227/227**, zero failures. Command from src/frontend:
  `node --experimental-strip-types --test app/admin/promotions/design-preview/*.test.ts lib/i18n/promotion-{economic,reference}-messages.test.ts lib/i18n/customer-audience-messages.test.ts lib/i18n/promotion-preview-architecture-messages.test.ts`
- Exact old/new FA/EN dictionary deep equality: 670/670 per language; 19/19 condition metadata exact; RU parity and language selection/format tests pass.
- Prior original snapshot native run: 204 passes + two test-file initialization failures (not a claim that Claude's distinct runner failed).
- The candidate is NOT fully typechecked and the actual frontend mount/browser and Host test suites were not run. TypeScript compiler, React dependencies, dotnet and the Windows execution environment are unavailable in this scratch workspace. Local Bridge list_projects and create_session returned -32603 Internal error, including latest retry. No Graphify command executed on Windows in this turn; the source tree and imports were inspected on the immutable snapshot. No proxy or provider settings touched. The worker's earlier genuine evidence is not a witness for these new source changes.

## Eight-gate independent status
| Gate | Status on integrated candidate |
| --- | --- |
| AQ01 (registry/i18n) | Improved source + pure tests pass; remaining shared fallback / fixture labels, typecheck and real UI verification required |
| AQ02 (authority/ownership) | Backend unchanged, full owning path audit/runtime not independently certified |
| AQ03 (public feature boundaries) | Identified deep imports and route reverse coupling repaired; full architecture suite pending |
| AQ04 (CQRS contracts) | Backend unchanged; complete endpoint/handler/validator/result audit and actual tests pending |
| AQ05 (shared UI) | No shared component changes; actual mount and browser verification pending |
| AQ06 (dependency boundaries) | Typed public ports repaired; full repository guard pending |
| AQ07 (size/cohesion/cycles) | Identified oversized source and cycle repaired; changed files <800; full architecture tests pending |
| AQ08 (Host architecture) | Host untouched; real 8/8 test on integrated SHA not run |

## Controlled final execution once Bridge is connected
1. Verify exact branch, remote SHA, dirty/untracked ownership, local AGENTS/ECC, Graphify orientation with GRAPHIFY_BACKEND=none. Never overwrite concurrent work. Read graph query/path output, validate against source. Check candidate diff and apply only matching clean paths; do not apply stale patch.
2. Architect performs actual compiler check, resolves any real compiler/guard failures without UI redesign or altering accepted finance. Run npm run typecheck; npm run test:architecture; full preview native+mount suite (worker 233 test reference, plus three new tests); npm run test:promotion-i18n and new architecture resource test; relevant module tests; dotnet test src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj --filter "FullyQualifiedName~ArchitectureBoundaryTests".
3. Single official final Fast Build on integrated source, existing Next :3000, Host :5088 untouched. Actual Chromium all accepted tabs, FA/EN/RU desktop/mobile; previous 51-check participation funding matrix, real references, material fingerprint and blocked states; comparison with owner-approved visuals. No production settlement, real consent, loyalty/wallet issuance, value contract or notification claims.
4. Refresh Graphify incrementally, independent ARCHITECT-REVIEW.md/.json and real architect-review-gate receipt; after every gate passes, commit only explicit corrected source/evidence and push FF only, verify exact remote SHA. Stop on real blocker instead of weakening tests or inventing contracts.
