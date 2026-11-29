# TB-297 continuation after 2f2f762f — adoption + operational attempt

Candidate `2f2f762f616c91a3e8b134e41ce997638d037bcf`.
PostgreSQL system ID `7644592530349551654`; existing DBs `tooba_alpha`, `tooba_marketplace`, `tooba_messaging`.
Existing SingleStore Host/Next identity preserved; SingleStore left active at the end.

## Marketplace provenance / lineage review (read-only)
- Target `tooba_marketplace`, OID `180368`, owner `admin`, UTF8 `en_US.utf8`, **0 active sessions** at review.
- Existing 74-relation DEV target; 12 migration-history schemas. Their max IDs
  (`20260827181000_AddSellerCeilingScope`, `20260904110000_AddArticleComments`, `20260823064756_SessionCredentialLifecycle`,
  `20260830060000_InitialMedia`, `20260827111240_InitialNotification`, `20260827180000_AddOrderLineCategoryIdSnapshot`,
  `20260827021507_InitialPageComposition`, `20260827215300_OrganizationProfileFields`, `20260823140000_InitialPayment`,
  `20260827200000_AddRefundDestination`, `20260827030000_InitialSettlement`, `20260827080717_AddStoryReviewOwnership`)
  are **all present in this repo** → compatible ancestor lineage, not an unrelated schema.
- Data is old synthetic DEV content (5 story fixtures, 3 old order lines, 3 payments, 3 users); historical DEV records in
  `docs/prompts/START-HERE-IF-CHATGPT-IS-LOST.md` document `tooba_marketplace` as the 74-table old DEV Marketplace target.
  Missing `offer.offer_history` was **not** treated as a reset reason.
- Backups (bytes outside Git): alpha `tooba_alpha-ac25…dump` SHA256 `1F2F688A2BF0138C8CC4A90B5C47866E9B2EF490DEA82DB99998AEA4EAA97344`;
  adopted Marketplace `tooba_marketplace-5439…dump` SHA256 `0B1687BEC31968495C638430F0AFC4B4373E73663CB03D355372A361683AC1A4`.
  No reset/drop/clone/manual marker.

## Single consolidated commissioning
- `Prepare -NoBrowser -AdoptMarketplaceOid 180368 -ExpectedMarketplaceSystemId 7644592530349551654` succeeded:
  Host/runner built once; alpha backup/status (33 modules, 0 pending); Marketplace backup/verified archive; explicit adoption
  marker/manifest; canonical Marketplace migrations applied; **both schema heads current, 0 pending**.
- Focused preflight: Host `38/38`, MigrationRunner `7/7`, PowerShell parser `0` errors, both `.cmd` wrappers point to the single script.
- Two allowed mechanical launcher corrections only: (1) PostgreSQL `Host`/`Database` parsing without the unsupported
  `DbConnectionStringBuilder` keyword; (2) readiness probe uses the real GET `/v1/admin/offers/creation-capabilities` instead of the
  405 GET `/v1/admin/offers?page=…`.
- SingleStore managed adoption: legacy PID 27076 stopped under the verified takeover; new managed SingleStore PID 42724 (then 7076)
  from `.tmp-dev-dual-edition/host`, DLL `38E5CF13C3C19E75792248D95D5EE9599BB3351079562DC5BC664C85A859EC18`, Next `NFIexR0swNsfJAbNUa-lx`, health 200.
- Marketplace switch: `-Edition Marketplace` failed with **"Host exited before readiness"** and performed its bounded rollback to
  SingleStore. The Marketplace Host itself was then run once through the script's `Serve` profile: it served with
  `Edition=Marketplace / DeploymentId=dev-marketplace / Tenant NULL`, bootstrapped party memberships, users, catalog products,
  pricing/tax, and Marketplace transport (see `.tmp-dev-dual-edition/Marketplace-58721…stdout.log`); 3 active Marketplace warehouses exist.
  The **detached one-click Marketplace start wrapper** is therefore not operational even though the profile can serve; this is the blocker.

## S01–S12
| ID | Status | Basis |
|---|---|---|
| S01 | PASS | Alpha preserved; verified backup; 33 modules zero pending; SingleStore active/health 200. |
| S02 | PASS | Marketplace adopted only after provenance/lineage/backup; OID/system match; no reset. |
| S03 | PASS | Both schema heads current/zero pending after canonical apply. |
| S04 | PARTIAL | Same DLL/Next and one managed SingleStore; Marketplace detached launch failed before readiness (manual Serve proved profile). |
| S05 | PARTIAL | Marketplace physical DB/edition proven by manual Serve logs and PG identity; not by one-click managed switch. |
| S06 | NOT_RUN | No stable managed Marketplace runtime for admin/seller auth acceptance (manual Serve did bootstrap real users/products). |
| S07 | NOT_RUN | Reference/allocation/Marketplace-owned warehouse acceptance not run beyond 3 warehouse rows. |
| S08 | NOT_RUN | Transport/outbox/media/keyring isolation not accepted end-to-end. |
| S09 | NOT_RUN | Persisted round-trip/cross-DB denial not accepted. |
| S10 | PARTIAL | Failed Marketplace start rolled back to SingleStore; same-mode SingleStore start works; unknown-unmanaged refusal not exercised. |
| S11 | NOT_RUN | Browser FA/EN/no-stale acceptance not run on a managed Marketplace. |
| S12 | PARTIAL | Source tests 38/38 + runner 7/7; both DB heads and SingleStore healthy; one-click Marketplace launcher blocker. |

## Final state
SingleStore active (`listeners=[7076]`, provenance SingleStore, prepared=true); Marketplace DB preserved/adopted/current; no product-code
changes; no screenshots; no new DB/host; alpha data intact.
