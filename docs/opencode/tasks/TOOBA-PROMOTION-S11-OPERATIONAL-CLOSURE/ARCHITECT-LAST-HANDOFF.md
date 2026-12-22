# S11 — architect hardening handoff

Starting delivery: 1ae47989a35e1c355a2d4552a16c5e46b8af9363. The seven-file migration-only delivery is preserved. This continuation does not change schema, guards, orchestration, ports or database state.

## Changes made by architect (source only)

- CampaignContractStore: re-resolve authoritative partner/offer/bundle facts for confirmation and existing publication/activation transitions; reject changed stored gift supplier; require future seller response deadline before start for marketplace confirmation; seller-scoped special-price targets and sale bundles must be seller-owned. Shared external gift suppliers remain permitted under existing draft semantics; their actual authority and approval remain gated.
- CampaignParticipationStore: refuse the legacy client-scope confirmation endpoint when an S11 revision exists. Do not issue misleading letters based on an arbitrary client digest. This is containment, NOT completed R02 consent.
- CampaignContractEditor: independent GET checks lifecycle mutation result; clear stale funding override selection after server ID remap/reload and prevent adding an override to an absent/already-overridden benefit.
- Existing gift behavior test now checks changed-supplier rejection and unchanged draft before recovery.

No local .NET/Next/DEV execution available to the architect. All changed-source executable checks NOT_RUN. Prior receipts are not claimed as proof for this commit.

## Single direct Claude task (implementation first, validation once)

Read the existing contract TASK.md and ARCHITECT-FINAL-CLOSURE.md for product semantics, but do not repeat the migration lane or reimplement source corrections.

1. Finish server-owned consent: bind actual persisted item scope, complete economic terms and recipient set to the frozen revision; display exact immutable terms to seller before accept; use existing participation aggregate/port/CQRS; reject expired, foreign, stale or missing consent; implement exclusion. Do not call the disabled legacy S11 confirm path or remove its containment.
2. Finish server-owned gift/bundle valuation: existing GiftValuation facts and authorized actor command, correct funding override authority, supplier and accepted value, independently reread; do not permit draft client approval or release the sixteen owner execution gates.
3. Connect existing approved S01–S10 authoring forms to the real typed contract and selection APIs: conditions, items, customers, all approved benefits, funding and limits, FA/EN/RU. Extract/reuse rather than redesign, no fixture/parallel modal. Preserve old revision history. Complete R04/R07/R08/R09 independent read/authorization checks. Prove save/confirm/edit-resave from server-returned IDs against real existing DEV DB.

Complete source work before final gates. Only affected checks, exact architecture baseline, applicable existing tests/EF consistency, typecheck, one integrated Fast Build/Marketplace switch on :5088/:3000. No browser/UI automation; no new branch/worktree/DB/port; no Paperclip changes; no guard weakening or fake receipt. Preserve dirty foreign files and use supported actual owner grant tied to current session. Do not fabricate grant/identity. Commit and fast-forward push only owned paths.

STOP_FOR_ARCHITECT_S11_FINAL_REVIEW only if genuinely complete; otherwise report actual concrete blocker and work delivered, not a repeated build-only checkpoint. Do not enter S12/S13.
