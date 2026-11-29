# TB-297 launcher final closure — candidate 5a81ebd47

System ID `7644592530349551654`; Marketplace OID `180368`; prepared Host DLL `38E5CF13C3C19E75792248D95D5EE9599BB3351079562DC5BC664C85A859EC18`; Next `NFIexR0swNsfJAbNUa-lx`. No build/Prepare/migration/DB recreation; S01–S03 and 38+7 tests preserved.

## Launcher verification
- PowerShell parser 0 errors; native stdout/stderr redirection proof in the same Windows PowerShell: stderr child exit 0 captured exactly, nonzero child exit 7 captured exactly.
- Failed Marketplace run recovery: `.launch.json` stage `native-exited`, hostPid 24028, exitCode null; Host log shows `Now listening`/`Application started` then `Hosting stopped`; no exception. The launcher failure was the strict-mode `tenantId` property on the Marketplace provenance (tenant is null/omitted), which stopped the otherwise healthy Host. Mechanical launcher correction only: `Property-Value` safe access (no product change).
- One-click `Start-Marketplace.cmd` now succeeds: managed Marketplace PID 41496, wrapper 7104. One-click `Start-SingleStore.cmd` same-mode succeeds with the existing PID. Same-mode Marketplace switch kept PID 41496 (no restart, no build).
- Unknown-owner refusal: benign listener PID 26028 on 5088 was **not killed**; switch refused `First adoption requires SingleStore -AdoptLegacy…`; owner remained 26028; then listener stopped and SingleStore restored.
- Bounded rollback observed on the earlier failed Marketplace attempt (rolled back to SingleStore); no new loop.

## S04–S12
| ID | Status | Evidence |
|---|---|---|
| S04 | PASS | One Host on 5088 and one Next; same prepared DLL/Next; managed Marketplace start succeeded. |
| S05 | PASS | Marketplace provenance `dev-marketplace`, tenant NULL, `marketplace` connection, actual `tooba_marketplace`. |
| S06 | PASS | Real dev admin + two linked sellers; both `product.edit` capabilities = 1. |
| S07 | PARTIAL | Catalog 1 product/variant, 3 Marketplace warehouses, positive Platform allocation 200 after authorized stock provisioning (`offeredQuantity=2`); **`fulfillment.shipping_types=0`** (7 legacy shipping methods only) — modern shipping types/methods acceptance incomplete. |
| S08 | PARTIAL | MP outbox rows `Marketplace/dev-marketplace/null`; Marketplace transport schema lives in `tooba_marketplace`; separate media root exists. Key-ring separation not configured/verified. |
| S09 | PARTIAL | MP→SS→MP→SS without rebuild: MP seed offer `ARM-LN-01` persisted, new SS Draft `TB297-SS-14e188a6` persisted; cross IDs absent in the other DB and API GET 404. No new uniquely tagged MP Draft because the single Marketplace catalog variant is already used by the two seed Active offers. |
| S10 | PASS | Same-mode no restart (PID unchanged), unknown-owner refusal without killing, bounded rollback evidence, prior managed mode restored. |
| S11 | PASS | Chromium: `localhost` Marketplace FA RTL/EN LTR and `ARM-LN-01` visible; `127.0.0.1` SingleStore FA RTL/EN LTR and SS SKU visible, no MP data; fresh contexts. |
| S12 | PARTIAL | Both DB heads current; SingleStore active/health 200; source tests 38+7; parser/redirection PASS; S07/S09 fixture/source gaps remain. |

## Final state
SingleStore active (PID 43452, health 200, prepared=true); both DBs preserved; no product-code change; no screenshots; no DB rebuild.
