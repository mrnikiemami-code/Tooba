# Scale performance validation — exact candidate eaa152e

Candidate/HEAD: `eaa152e0a633ad62e3e1a2a3e51ec2bfad501ef5`; branch `opencode/iso-agents-002`.
No migration, frontend build, infrastructure or source change; test project compiled once for alpha, marketplace used `--no-build`.

## Results — 5/5 each, 0 failed/skipped
| Case | tooba_alpha | tooba_marketplace |
|---|---:|---:|
| 15k stage | 209 ms | 227 ms |
| 15k selected page | 31 ms | 30 ms |
| 15k confirm | 125 ms | 121 ms |
| 15k independent count | 2 ms | 2 ms |
| 500k stage | 5,920 ms | 6,065 ms |
| 500k selected page | 444 ms | 441 ms |
| 500k confirm | 3,232 ms | 3,261 ms |
| 500k independent count | 25 ms | 21 ms |

Both test runs: total duration **15 s** each, exit 0. Test-owned cleanup passed.

## Comparison to prior aggregate confirmation + count at 500k
- alpha: 42,350 ms → **3,257 ms** (confirm 3,232 + count 25); approx **92.3% reduction**.
- marketplace: 43,166 ms → **3,282 ms** (confirm 3,261 + count 21); approx **92.4% reduction**.
These are measured Promotion-only synthetic harness results, not production HTTP latency; the controlled Order seam remains synthetic.

## Query/correctness controls
- 15k/500k comparable cases: **effective SQL readers 1; admission streams 1; explicit admission batches 0**.
- Sparse 2,100-of-15,000: **one Promotion reader, 11 bounded admission calls**, exact committed count.
- Tree/delta/replay/scope/confirm/cancel and independent reread passed.
- Denied last/removed identity rollback and retry passed; all-matching rollback and concurrent same-key retry preserved exact membership.
- No failed/skipped test.

## Boundary
Real Order-provider SQL plans, authenticated HTTP, third locale, connected UI and full AQ acceptance remain NOT_RUN/outside this harness. No S06.

Raw TRX: `customer-provider-scale-alpha.trx`, `customer-provider-scale-marketplace.trx`.

STOP_FOR_ARCHITECT.
