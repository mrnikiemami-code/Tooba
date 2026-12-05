# TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A

Task-ID: TOOBA-CAMPAIGN-CUSTOMER-CHECKPOINT-A
Parent-Task: TOOBA-CAMPAIGN-CUSTOMER-SELECTION-10 / Checkpoint A (S01–S03)
Repository: mrnikiemami-code/Tooba
Branch: opencode/iso-agents-002
Expected-Base-SHA: 2180b3a5aeb94bc4301b19d7bc1e026081cbc546
Channel: existing isolated OpenCode workspace
Worker-Id: existing assigned OpenCode worker
Agent-Type: opencode
Model: metisdeepseek/deepseek-v4-flash (existing configured model)
Protocol: TOOBA-OPENCODE-DELIVERY-V1@1.5.3
automaticNextImplementationTask: NONE
Stop: STOP_FOR_ARCHITECT

## Scope and delivery

Owner requested a technical delivery immediately after S03. This is a bounded **validation-only checkpoint**, not complete feature acceptance. Source is already pushed. Read AGENTS.md, DEV-HOST-TEST-POLICY, ARCHITECT-DELIVERY-METHOD §3B and ARCHITECT-QUALITY-GATE. Do not switch branch, overwrite dirty work, create new ports, hosts, DBs, branches or worktrees. No product redesign or S04 implementation. Only permitted narrow mechanical compile corrections under current governance, separately committed with evidence; substantive changes return to architect.

S02-S03 own campaign selection and sparse session persistence in Promotion, using Order User IDs, no foreign module access. Internal CQRS has no authorized public endpoint yet; existing /admin/promotions/design-preview is fixture UI, not persisted selection. No connected store/browser lifecycle or scale PASS may be inferred. Source-only open/retry/cancel/confirm tests and provider metadata are not independent owning-provider write/reread tests.

## Requirements

- **A01** Build exact pushed source. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.
- **A02** Execute S02 domain source tests. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.
- **A03** Execute S03 domain lifecycle tests. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.
- **A04** Execute migration metadata tests and inspect additive SQL. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.
- **A05** Safely apply and independently verify both DEV migrations. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.
- **A06** Existing visual smoke, not connected UI. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.
- **A07** Report gaps and stop; no false runtime claim. See each exact GIVEN/action/expected/forbidden/oracle in ACCEPTANCE-MATRIX.json.

## Execution

1. Preflight once: fetch origin, verify existing branch and expected source ancestor, fast-forward only; verify actual source diff from S01 through candidate, existing Host :5088, Next :3000, actual edition/server/tenant DB identities, and restorable backups. No build loop. Do not write unknown targets. Record exact source and artifact identity.
2. Run from repo root once:
`dotnet test src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj --filter "FullyQualifiedName~CampaignCustomerSelectionSetTests|FullyQualifiedName~CampaignCustomerEditSessionTests|FullyQualifiedName~PromotionAuthoringMigrationMetadataTests|FullyQualifiedName~PromotionSelectionEditSessionTests|FullyQualifiedName~CommercialCampaignAuthoringTests" --logger "trx;LogFileName=checkpoint-a.trx"`
This builds the affected projects. Record raw output, TRX, exit codes; inspect errors before any retry. Run focused existing applicable architecture guards without weakening them. Check S03 migration script and frozen model against provider metadata, including additive and downgrade behavior; do not actually downgrade.
3. Using existing configured DEV migration mechanism only, apply pending Promotion migrations to confirmed tooba_alpha and tooba_marketplace, once each, with verified backup and current Host/edition identity. Expected IDs: 20261205153000_CampaignCustomerSelectionFoundation and 20261205164000_CampaignCustomerEditSessions. Independently query EF migration history and pg_catalog for campaign_customer_selection_sets, campaign_customer_selection_members, campaign_customer_edit_sessions, campaign_customer_edit_members; confirm unique scope/membership keys, revision/count/side constraints and FKs in Promotion schema. Preserve existing rule tables and data. No manual schema edits to fake success. If a DB is unverified or a migration fails, record exact evidence and continue other safe checks.
4. Build/restart existing Host only if necessary for actual candidate environment. Keep matching existing frontend artifact, otherwise one needed frontend build. Open real existing :3000 localized preview route /admin/promotions/design-preview, verify customer tabs and capture desktop screenshot/actual URL. Preview remains fixture-only; no connected selection claim. No Impeccable redesign (NO_UI_CHANGE); no new OpenSpec proposal for verification-only checkpoint. Record existing applicable spec status honestly.
5. Execution budget: one preflight, one focused test run, one needed build per affected artifact, one migration per authorized edition, one preview smoke. At most one diagnosed mechanical correction and affected rerun. Show start/exit of phases; don't interrupt active migration. Use bounded per-case browser timeouts 15–30 seconds. Keep logs/receipts local to task directory; no full logs in chat.
6. Record each matrix test PASS/FAIL/NOT_RUN and concrete facts, evidence hashes, source/build identity and cleanup as applicable in RESULT.md/RECEIPTS.md and machine-readable manifest. Use current OpenCode verifier/quality rules for evidence; no self-acceptance. Explicitly report AQ-01..08 dispositions for changed scope, untouched UI and remaining locale authority gap. Final acceptance is not part of this checkpoint; independent store tests, owner-authorized API integration, full campaign-tree linkage, expiry cleanup, 15k/500k actual selection and connected UI remain open. Stop for architect; no S04.

Exit: READY_FOR_ARCHITECT_REVIEW only if required executed checkpoint cases pass; otherwise BLOCKED_PREFLIGHT / BLOCKED_IMPLEMENTATION / BLOCKED_EVIDENCE with exact reason. No artificial PASS for a deferred case. Report exact commit, test counts, migrations per edition and preview link.
