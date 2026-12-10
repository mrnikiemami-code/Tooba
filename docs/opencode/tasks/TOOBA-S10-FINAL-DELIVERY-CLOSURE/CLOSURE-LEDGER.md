# TOOBA-S10 — consolidated S01–S10 closure ledger

- Base/verified product SHA: `2702505aadbf56352867e73de451a096bf017609` (fast-forward only)
- No product-source change exists between the accepted runtime evidence and this base. This S10 pass added documentation and one missing acceptance check only; no rebuild, no backend test rerun, no 15K/500K repeat.
- Existing environment: Host :5088 and Next :3000 healthy (`s10-services-and-sizedebt.txt`); PostgreSQL `tooba_alpha` / `tooba_marketplace`.

## Stage ledger

| Stage | Scope | Accepted source SHA | Evidence | Status |
|---|---|---|---|---|
| S01–S05 | Promotion campaign customer persistence, sparse edits, all-matching, scale | `eaa152e0a633ad62e3e1a2a3e51ec2bfad501ef5` | `docs/opencode/tasks/TOOBA-CAMPAIGN-CUSTOMER-S01-S05-AUDIT/SCALE-EVIDENCE.md` | ACCEPTED (15K/500K synthetic Promotion harness, both editions) |
| S06 | Membership lifecycle and seller isolation | lifecycle `430976791e511ff7f8f61755ff3931c1f6ecf37c`; seller fixture `98fc5123256751997ede5c3309a113a60c4781a3` | `S06-LIFECYCLE-FINAL-EVIDENCE.md`, `S06-SELLER-FIXTURE-FINAL-EVIDENCE.md` | ACCEPTED (scoped; private fixture seller, not production login) |
| S07 | Final customer-targeting integration | `8b2aa23e74330e1194982bb501065720de4edf18` | `S07-FINAL-INTEGRATION-EVIDENCE.md` | ACCEPTED (8/8 focused, 30/30 targeting, 101/101 grid; three pre-existing FE debts recorded) |
| S08-A | Reference activation and campaign exclusion UI | `e2cbd702a30e2df524ad242b87e23e1008f401e1` | `docs/opencode/tasks/TOOBA-S08-A/evidence/final-closure/ACCEPTANCE-MATRIX-RECONCILED.md`; `evidence/reference-activation/` | ACCEPTED for scope; Marketplace seller browser and owner visual pending |
| S08-B | Scoped management and assignment UI; 45-route candidate contract | implementation `ca71eb8fae7164af788740ea4e8c1b4f0fed5b6d`; tests `2fbf2cb2f91286ab60cd97485fae25a864ed49c0`, `8beb3c729f324f4b2f727b8adaa5bdd41d45de2b` | `docs/opencode/tasks/TOOBA-S08-B/evidence/ACCEPTANCE-MATRIX.md`; runtime TRX/logs | ACCEPTED (B01–B10; 45-route/6 HTTP both editions, lifecycle 6/6, bulk 21×2 + 500K, Promotion 6×2, typed eligibility 2/2) |
| S08-B correction | Bounded pending targets, no membership enumeration, real routes/resources/identity | source `554563595623d367cb5644237ccdcbf5a07c9494` (`67d9b058`, `56979f88`, `b633a6a0`) | evidence `9387c9e0ab00d76a4579e47c8efc4ad96caf3144`; `evidence/correction-closure/` | ACCEPTED (typecheck, 27 focused, grid 101, targeting 60, S07 13; browser F01–F16 with bounded network; F02 NOT_RUN; owner visual pending) |
| S08 disposition | Technical core accepted; residual acceptance boundaries | `5cca436910ef2e398b6560e62bb27bb756858626` (docs-only) | `docs/opencode/tasks/TOOBA-S08-B/ARCHITECT-FINAL-DISPOSITION.md` | ACCEPTED |
| S09 | Source-first architecture audit (operational checklist) | `484d328304d4de2acb8555e65edbff2beee613a0` (docs-only over 5cca) | `docs/opencode/tasks/TOOBA-S09-FINAL-ARCHITECTURE-AUDIT/ARCHITECTURE-AUDIT.md` | SCOPED AUDIT ACCEPTED; canonical gate explicitly separated by the disposition |
| S09 disposition | Canonical gate remains open; identifier mismatch corrected | `2702505aadbf56352867e73de451a096bf017609` (docs-only) | `ARCHITECT-DISPOSITION.md` | ACCEPTED |
| S10 | Final delivery closure: canonical reconciliation, missing large-picker check, gate inputs | evidence commit `276e8872b38318ab3b1e05ede65983908714fe3b`; closure docs in the commit carrying this file | this directory; `evidence/correction-closure/large-picker-acceptance.json` | DELIVERED — pending final architect review |

## What was newly executed in S10

Exactly one genuinely missing acceptance check from the disposition:

- **Large reference picker with nonempty server-side search** — created 21 identifiable disposable groups, confirmed the picker switches from the local multiselect to the paginated `AppGridSelectionDialog` (`s08-audience-grid`), typed `S10P-2`, and captured the real request `GET /references/CustomerGroup?activeOnly=true&page=1&pageSize=20&search=S10P-2` → `totalCount 2` (`S10P-20`, `S10P-21`). Evidence: `evidence/correction-closure/large-picker-acceptance.json` and `s10-large-picker-search-fa.png`. Fixtures were retired (21/21) and the disposable campaign was deleted; postchecks show 0 active `S10P-*` masters and 0 campaign rows.

No other scenario was executed; everything else reuses the accepted evidence listed above. Marketplace seller browser acceptance remains NOT_RUN on this SingleStore deployment; owner visual acceptance remains pending.

## S10 final validation addendum (architect-owned corrections)

Validated source SHA `b3f242c0b2803e02fbb858180362236c78121a8a` (seven-file correction over base `4272129d8`), evidence commits `71d6e224` (validation) and `4ebaa539` (preserved service-log tails).

- **AQ-04** — candidate query/hydrate now dispatch `ISender` to registered MediatR handlers returning `Result<T>`; authorized seller/market scope, 20-row/20-identity bounds, duplicate/empty rejection and the existing `customer-audience.invalid` contract preserved; no direct directory injection; no Host production change. Executed: affected backend builds (0 errors), new `AudienceCandidateQueryTests` + `AudiencePresentationTests` (4/4), affected candidate HTTP acceptance both editions (6/6).
- **AQ-07** — `ServerAllMatchingPanels.tsx` extracted (95 guard-counted lines); `AppGridSelectionDialog.tsx` 840 → 795 (physical 794). The dialog no longer appears in the size-guard violation output; remaining guard failures are pre-existing unrelated files; no guard/baseline change. Executed: typecheck 0, architecture guards 8/12 with the dialog violation removed, grid 101/101, customer-targeting 60/60, one frontend build + Next refresh, focused browser run 9/9 (candidate search, explicit selection, all-matching confirmation/count, clear, cancel, commit+reopen, RTL/LTR, bounded traffic).
- Performance invariants unchanged (no diff in Order/Promotion/bulk/infrastructure/Host); 15K/500K evidence reused.
- Fixture cleanup exact: 2 checkouts, 2 states, 2 periods deleted; group retired; postcheck 0/0/0.
- Remaining boundaries unchanged: Marketplace seller browser NOT_RUN (SingleStore), owner visual PENDING_OWNER, pre-existing unrelated architecture debt recorded.

Canonical blockers from the previous S10 package (AQ-04 mediator bypass, AQ-07 dialog size) are now resolved by the architect correction and validated above. The architect-review gate remains NOT_RUN pending the architect-authored receipt; inputs are updated in `ARCHITECT-REVIEW-INPUTS.json`.
